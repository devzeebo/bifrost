using Orchestraion.WorkItems.Projections;
using Marten;

namespace Orchestraion.WorkItems.Queries;

public static class GetWorkItemHandler
{
    [WolverineQuery("/get-work-item/{id}")]
    public static Task<GetWorkItemApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new GetWorkItemApi.Query { Id = id }, session);

    public static async Task<GetWorkItemApi.Response> Handle(
        GetWorkItemApi.Query query,
        IQuerySession session
    )
    {
        var item =
            await session.LoadAsync<WorkItemView.Model>(query.Id)
            ?? throw new NotFoundException($"Work item {query.Id} not found.");

        return new GetWorkItemApi.Response
        {
            Id = item.Id,
            Data = item.Data,
            Status = item.Status,
            Metadata = item.Metadata,
            IsDeleted = item.IsDeleted,
            Relationships =
            [
                .. item.Relationships.Select(r => new GetWorkItemApi.Response.Relationship
                {
                    RelationshipTypeId = r.RelationshipTypeId,
                    Word = r.Word,
                    Direction = r.Direction,
                    RelatedWorkItemId = r.RelatedWorkItemId,
                }),
            ],
        };
    }
}
