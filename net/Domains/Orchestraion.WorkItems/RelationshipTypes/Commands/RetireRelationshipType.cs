using Orchestraion.RelationshipTypes.Aggregate;
using Orchestraion.RelationshipTypes.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.RelationshipTypes.Commands;

public static class RetireRelationshipTypeHandler
{
    public static void Validate(RetireRelationshipTypeApi.Command command, RelationshipType type)
    {
        if (!type.IsActive)
        {
            throw new CommandValidationException("Relationship type is already retired.");
        }
    }
    [WolverinePost("/retire-relationship-type"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(RetireRelationshipTypeApi.Command command, RelationshipType type) =>
        [
            new RelationshipTypeRetired(type.Id, type.ForwardWord, type.InverseWord),
        ];
}
