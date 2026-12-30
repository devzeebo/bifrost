using Orchestraion.Orchestrator.Contracts;

namespace Orchestraion.Gateway;

public interface IVirtualKeyQuotaClient
{
    Task<GetVirtualKeyQuotaApi.Response> GetQuota(CancellationToken ct = default);
}
