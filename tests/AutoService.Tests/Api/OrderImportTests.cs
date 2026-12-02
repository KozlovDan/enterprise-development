using System.Net.Http.Json;
using AutoService.Contracts.Dtos;
using AutoService.Contracts.Grpc;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;

namespace AutoService.Tests.Api;

/// <summary>Проверки клиентского gRPC-потока заказов с сохранением в MySQL.</summary>
public class OrderImportTests : ApiTestBase
{
    /// <summary>Идентификаторы из ответа gRPC ведут к сохранённым заказам.</summary>
    [Fact]
    public async Task Import_SavesEveryOrderInStream()
    {
        var token = TestContext.Current.CancellationToken;
        using var channel = GrpcChannel.ForAddress(Client.BaseAddress!, new GrpcChannelOptions { HttpClient = Client });
        var importer = new OrderImport.OrderImportClient(channel);
        var references = await importer.GetReferencesAsync(new Empty(), cancellationToken: token);
        var order = NewOrder(references);
        using var call = importer.Import(cancellationToken: token);
        await call.RequestStream.WriteAsync(order, token);
        await call.RequestStream.WriteAsync(order, token);
        await call.RequestStream.CompleteAsync();

        var result = await call.ResponseAsync;
        Assert.Equal(2, result.OrderIds.Count);
        Assert.NotEqual(result.OrderIds[0], result.OrderIds[1]);
        foreach (var id in result.OrderIds)
        {
            var saved = await Client.GetFromJsonAsync<OrderDto>($"/api/orders/{id}", token);
            Assert.NotNull(saved);
            Assert.Equal(order.CarId, saved.CarId);
            Assert.Equal(order.ClientId, saved.ClientId);
            Assert.Equal(order.MechanicId, saved.MechanicId);
            Assert.Equal(order.WorkTypeIds, saved.WorkTypeIds);
        }
    }

    /// <summary>Ошибка во втором заказе откатывает первый заказ той же партии.</summary>
    [Fact]
    public async Task Import_RollsBackBatchWhenSecondOrderIsInvalid()
    {
        var token = TestContext.Current.CancellationToken;
        using var channel = GrpcChannel.ForAddress(Client.BaseAddress!, new GrpcChannelOptions { HttpClient = Client });
        var importer = new OrderImport.OrderImportClient(channel);
        var references = await importer.GetReferencesAsync(new Empty(), cancellationToken: token);
        var order = NewOrder(references);
        var invalid = order.Clone();
        invalid.WorkTypeIds.Add(invalid.WorkTypeIds[0]);

        using var call = importer.Import(cancellationToken: token);
        await call.RequestStream.WriteAsync(order, token);
        await call.RequestStream.WriteAsync(invalid, token);
        await call.RequestStream.CompleteAsync();

        var error = await Assert.ThrowsAsync<RpcException>(async () => await call.ResponseAsync);
        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        var orders = await Client.GetFromJsonAsync<OrderDto[]>("/api/orders", token);
        Assert.NotNull(orders);
        Assert.Equal(28, orders.Length);
    }

    private static GeneratedOrder NewOrder(OrderReferences references)
    {
        var car = references.Cars[0];
        var mechanic = references.Mechanics[0];
        return new()
        {
            CarId = car.CarId,
            ClientId = car.ClientId,
            MechanicId = mechanic.MechanicId,
            WorkTypeIds = { mechanic.WorkTypeIds[0] },
            AcceptedAt = Timestamp.FromDateTimeOffset(new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero))
        };
    }
}
