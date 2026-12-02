using System.ComponentModel.DataAnnotations;
using AutoService.Contracts.Grpc;

namespace AutoService.Generator;

internal sealed class GeneratorOptions
{
    [Required]
    public string ApiAddress { get; set; } = string.Empty;

    [Range(1, OrderImportLimits.MaxOrders)]
    public int OrderCount { get; set; } = 5;

    [Range(1, 600)]
    public int TimeoutSeconds { get; set; } = 60;
}
