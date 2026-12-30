using System.Text.Json.Nodes;
using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class CreateAttachedWorkItemApi
{
    public sealed record Command
    {
        public required Guid WorkItemId { get; init; }
        public required Guid WorkflowId { get; init; }
        public required JsonNode Data { get; init; }

        /// <summary>
        /// Optional parent work item (e.g. a delegate workflow root) that spawned this run.
        /// Stamped as metadata.parentWorkItemId.
        /// </summary>
        public Guid? ParentWorkItemId { get; init; }

        /// <summary>
        /// Optional relative workspace folder under the worker workspaces root.
        /// When set, this run reuses that folder (e.g. after Git Clone and Branch)
        /// instead of minting a new empty workspace.
        /// </summary>
        public string? Workspace
        {
            get;
            init
            {
                if (value is null)
                {
                    field = null;
                    return;
                }

                var trimmed = value.Trim();
                if (trimmed.Length == 0)
                {
                    field = null;
                    return;
                }

                if (System.IO.Path.IsPathRooted(trimmed))
                {
                    throw new ContractValidationException(
                        "Workspace must be a relative path under the workspaces root."
                    );
                }

                var segments = trimmed.Split(
                    ['/', '\\'],
                    StringSplitOptions.RemoveEmptyEntries
                );
                if (segments.Length == 0 || segments.Any(s => s is "." or ".."))
                {
                    throw new ContractValidationException(
                        $"Workspace '{trimmed}' is not a safe relative path."
                    );
                }

                field = string.Join('/', segments);
            }
        }

        public required string Status
        {
            get;
            init
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ContractValidationException("Status is required.");
                }

                field = value.Trim().ToLowerInvariant();
            }
        }
        public required string Actor
        {
            get;
            init
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ContractValidationException("Actor is required.");
                }

                field = value.Trim();
            }
        }
        public required string Reason
        {
            get;
            init
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ContractValidationException("Reason is required.");
                }

                field = value.Trim();
            }
        }
    }
}
