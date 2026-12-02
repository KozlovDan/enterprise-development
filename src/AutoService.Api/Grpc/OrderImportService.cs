using AutoService.Application.Interfaces;
using AutoService.Contracts.Dtos;
using AutoService.Contracts.Grpc;
using AutoService.Domain.Exceptions;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace AutoService.Api.Grpc;

/// <summary>Справочники для генератора и потоковый импорт заказов в автосервис.</summary>
/// <param name="cars">Сервис автомобилей и их владельцев.</param>
/// <param name="mechanics">Сервис механиков.</param>
/// <param name="works">Сервис прейскуранта.</param>
/// <param name="orders">Сервис проверки и сохранения заказов.</param>
public class OrderImportService(ICarService cars, IMechanicService mechanics, IWorkTypeService works, IOrderService orders)
    : OrderImport.OrderImportBase
{
    /// <inheritdoc />
    public override async Task<OrderReferences> GetReferences(Empty request, ServerCallContext context)
    {
        var result = new OrderReferences();
        foreach (var car in await cars.GetAllAsync())
        {
            result.Cars.Add(new CarOwner { CarId = car.Id, ClientId = car.OwnerId });
        }

        var worksByCategory = (await works.GetAllAsync()).ToLookup(work => work.Category, work => work.Id);
        foreach (var mechanic in await mechanics.GetAllAsync())
        {
            var matchingWorks = worksByCategory[mechanic.Specialization];
            if (matchingWorks.Any())
            {
                var entry = new MechanicWork { MechanicId = mechanic.Id };
                entry.WorkTypeIds.AddRange(matchingWorks);
                result.Mechanics.Add(entry);
            }
        }

        return result;
    }

    /// <inheritdoc />
    public override async Task<ImportResult> Import(IAsyncStreamReader<GeneratedOrder> requestStream, ServerCallContext context)
    {
        List<OrderRequest> requests = [];
        await foreach (var order in requestStream.ReadAllAsync(context.CancellationToken))
        {
            if (requests.Count == OrderImportLimits.MaxOrders)
            {
                throw new RpcException(new(StatusCode.ResourceExhausted, $"Партия ограничена {OrderImportLimits.MaxOrders} заказами."));
            }

            requests.Add(new OrderRequest
            {
                CarId = order.CarId,
                ClientId = order.ClientId,
                MechanicId = order.MechanicId,
                WorkTypeIds = order.WorkTypeIds.ToArray(),
                AcceptedAt = ReadDate(order.AcceptedAt, "accepted_at"),
                ReturnedAt = ReadDate(order.ReturnedAt, "returned_at")
            });
        }

        if (requests.Count == 0)
        {
            throw new RpcException(new(StatusCode.InvalidArgument, "Передайте хотя бы один заказ."));
        }

        try
        {
            var ids = await orders.ImportAsync(requests, context.CancellationToken);
            var result = new ImportResult();
            result.OrderIds.AddRange(ids);
            return result;
        }
        catch (DomainValidationException error)
        {
            throw new RpcException(new(StatusCode.InvalidArgument, error.Message));
        }
        catch (EntityConflictException error)
        {
            throw new RpcException(new(StatusCode.FailedPrecondition, error.Message));
        }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 or 1451 or 1452 })
        {
            throw new RpcException(new(StatusCode.FailedPrecondition, "Партия заказов нарушает ограничения базы данных."));
        }
    }

    private static DateTimeOffset? ReadDate(Timestamp? value, string field)
    {
        try
        {
            return value?.ToDateTimeOffset();
        }
        catch (InvalidOperationException)
        {
            throw new RpcException(new(StatusCode.InvalidArgument, $"Некорректная дата в поле {field}."));
        }
    }
}
