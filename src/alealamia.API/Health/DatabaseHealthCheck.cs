using alealamia.Infrastructure.Persistence.Context;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace alealamia.API.Health
{
    /// <summary>Ready only when the database answers. Reports nothing about the cause, so no internal detail leaks.</summary>
    public sealed class DatabaseHealthCheck : IHealthCheck
    {
        private readonly ApplicationDbContext _context;

        public DatabaseHealthCheck(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                return await _context.Database.CanConnectAsync(cancellationToken)
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy("The database is not reachable.");
            }
            catch (Exception)
            {
                return HealthCheckResult.Unhealthy("The database is not reachable.");
            }
        }
    }
}
