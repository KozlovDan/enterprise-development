namespace AutoService.Contracts.Grpc;

/// <summary>Ограничения клиентского потока заказов автосервиса.</summary>
public static class OrderImportLimits
{
    /// <summary>Максимальное число заказов в одной партии.</summary>
    public const int MaxOrders = 100;
}
