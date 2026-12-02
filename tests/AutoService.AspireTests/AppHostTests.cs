using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace AutoService.AspireTests;

/// <summary>Запуск MySQL, миграций, API и генератора через Aspire.</summary>
public class AppHostTests
{
    /// <summary>Генератор запускается после готовности API и сохраняет заказы через gRPC.</summary>
    [Fact]
    public async Task AppHost_SavesGeneratedOrdersThroughGrpc()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var token = timeout.Token;
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AutoService_AppHost>(
            ["Testing=true", $"Parameters:mysql-password={password}", "Generator:OrderCount=3"], token);
        await using var app = await builder.BuildAsync(token);
        await app.StartAsync(token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("api", token);
        var state = await app.ResourceNotifications.WaitForResourceAsync("generator",
            [KnownResourceStates.Finished, KnownResourceStates.Exited, KnownResourceStates.FailedToStart], token);
        Assert.NotEqual(KnownResourceStates.FailedToStart, state);
        using var client = app.CreateHttpClient("api", "http");
        using var health = await client.GetAsync("/health", token);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        var orders = await client.GetFromJsonAsync<JsonElement>("/api/orders", token);
        Assert.Equal(31, orders.GetArrayLength());
        var cost = await client.GetFromJsonAsync<JsonElement>("/api/orders/1/total-cost", token);
        Assert.Equal(1600.75m, cost.GetProperty("totalCost").GetDecimal());
        using var created = await client.PostAsJsonAsync("/api/clients",
            new { fullName = "Проверка Aspire", phone = "+79991234567" }, token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var saved = await client.GetAsync(created.Headers.Location, token);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }
}
