using AutoService.Contracts.Grpc;
using AutoService.Generator;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
builder.Services.AddOptions<GeneratorOptions>()
    .BindConfiguration("Generator")
    .ValidateDataAnnotations()
    .Validate(settings => Uri.TryCreate(settings.ApiAddress, UriKind.Absolute, out var address) &&
        address.Scheme is "http" or "https", "Generator:ApiAddress должен быть HTTP или HTTPS адресом сервера gRPC.");

using var host = builder.Build();
await host.StartAsync();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OrderGenerator");
var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
try
{
    var settings = host.Services.GetRequiredService<IOptions<GeneratorOptions>>().Value;
    using var channel = GrpcChannel.ForAddress(settings.ApiAddress);
    var client = new OrderImport.OrderImportClient(channel);
    var deadline = DateTime.UtcNow.AddSeconds(settings.TimeoutSeconds);
    var token = lifetime.ApplicationStopping;

    var references = await client.GetReferencesAsync(new Empty(), deadline: deadline, cancellationToken: token);
    if (references.Cars.Count == 0 || references.Mechanics.Count == 0)
    {
        logger.LogError("Для генерации нужны автомобили с владельцами и механики с подходящими видами работ.");
        return 1;
    }

    var factory = new OrderFactory(references, DateTimeOffset.UtcNow);
    using var call = client.Import(deadline: deadline, cancellationToken: token);
    for (var index = 0; index < settings.OrderCount; index++)
    {
        await call.RequestStream.WriteAsync(factory.Create(), token);
    }

    await call.RequestStream.CompleteAsync();
    var result = await call.ResponseAsync;
    logger.LogInformation("Сохранено заказов: {Count}. Идентификаторы: {OrderIds}",
        result.OrderIds.Count, string.Join(", ", result.OrderIds));
    return 0;
}
catch (OptionsValidationException error)
{
    logger.LogError(error, "Проверьте параметры генератора.");
    return 1;
}
catch (RpcException error)
{
    logger.LogError("Сервер не подтвердил импорт. Код {StatusCode}: {Detail}", error.StatusCode, error.Status.Detail);
    return 1;
}
finally
{
    await host.StopAsync();
}
