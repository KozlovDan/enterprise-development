using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

var password = builder.AddParameter("mysql-password", secret: true);
var mysql = builder.AddMySql("mysql", password).WithImageTag("8.4");
if (!builder.Configuration.GetValue<bool>("Testing"))
{
    mysql.WithDataVolume("autoservice-mysql-data");
}
var database = mysql.AddDatabase("autoservice");

var migrations = builder.AddProject<Projects.AutoService_Migrations>("migrations")
    .WithReference(database).WaitFor(database);

var api = builder.AddProject<Projects.AutoService_Api>("api", options => options.ExcludeLaunchProfile = true)
    .WithHttpEndpoint(name: "http", env: "Rest__Port")
    .WithHttpEndpoint(name: "grpc", env: "Grpc__Port")
    .WithEndpoint("grpc", endpoint => endpoint.Transport = "http2")
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", builder.Environment.EnvironmentName)
    .WithReference(database)
    .WithHttpHealthCheck("/health", endpointName: "http")
    .WaitForCompletion(migrations);

var generator = builder.AddProject<Projects.AutoService_Generator>("generator")
    .WithEnvironment("Generator__ApiAddress", api.GetEndpoint("grpc"))
    .WaitFor(api);

if (builder.Configuration["Generator:OrderCount"] is { } orderCount)
{
    generator.WithEnvironment("Generator__OrderCount", orderCount);
}

builder.Build().Run();
