using AutoService.Contracts.Grpc;
using Bogus;
using Google.Protobuf.WellKnownTypes;

namespace AutoService.Generator;

internal sealed class OrderFactory(OrderReferences references, DateTimeOffset now)
{
    private readonly Faker _faker = new();

    public GeneratedOrder Create()
    {
        var car = _faker.PickRandom<CarOwner>(references.Cars);
        var mechanic = _faker.PickRandom<MechanicWork>(references.Mechanics);
        var count = _faker.Random.Int(1, Math.Min(mechanic.WorkTypeIds.Count, 3));
        var acceptedAt = now.AddDays(-_faker.Random.Int(1, 30)).AddMinutes(-_faker.Random.Int(0, 1439));
        var order = new GeneratedOrder
        {
            CarId = car.CarId,
            ClientId = car.ClientId,
            MechanicId = mechanic.MechanicId,
            AcceptedAt = Timestamp.FromDateTimeOffset(acceptedAt)
        };
        order.WorkTypeIds.AddRange(_faker.Random.Shuffle(mechanic.WorkTypeIds).Take(count));
        if (_faker.Random.Bool())
        {
            order.ReturnedAt = Timestamp.FromDateTimeOffset(acceptedAt.AddMinutes(_faker.Random.Int(30, 240)));
        }

        return order;
    }
}
