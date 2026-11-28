using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediGuard.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MediGuard.Services
{
    /// <summary>
    /// Nightly inventory sweep: freezes batches that passed their expiry date and raises
    /// expiry / low-stock alerts for the branch alert feed. Runs once at start-up, then daily.
    /// </summary>
    public class ExpiryScannerHostedService : BackgroundService
    {
        private const int NearExpiryWarningDays = 60;
        private const int DefaultLowStockThreshold = 10;

        private readonly IServiceScopeFactory _serviceScopeFactory;
        private readonly IHostApplicationLifetime _applicationLifetime;
        private readonly ILogger<ExpiryScannerHostedService> _logger;
        private readonly TimeSpan _checkInterval = TimeSpan.FromHours(24);

        public ExpiryScannerHostedService(
            IServiceScopeFactory serviceScopeFactory,
            IHostApplicationLifetime applicationLifetime,
            ILogger<ExpiryScannerHostedService> logger)
        {
            _serviceScopeFactory = serviceScopeFactory;
            _applicationLifetime = applicationLifetime;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Hosted services start before Kestrel binds its ports. Waiting for "application started"
            // keeps the first sweep from racing a start-up failure (for example a port that is already
            // in use) and then resolving services from a container that is already being disposed.
            if (!await WaitForApplicationStartedAsync(stoppingToken))
            {
                return;
            }

            TryLog(() => _logger.LogInformation("Expiry scanner hosted service started."));

            while (!stoppingToken.IsCancellationRequested)
            {
                await SweepAsync(stoppingToken);

                try
                {
                    await Task.Delay(_checkInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task<bool> WaitForApplicationStartedAsync(CancellationToken stoppingToken)
        {
            if (_applicationLifetime.ApplicationStarted.IsCancellationRequested)
            {
                return true;
            }

            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            using var startedRegistration = _applicationLifetime.ApplicationStarted.Register(
                static state => ((TaskCompletionSource)state!).TrySetResult(), started);
            using var stoppingRegistration = stoppingToken.Register(
                static state => ((TaskCompletionSource)state!).TrySetCanceled(), started);

            try
            {
                await started.Task.ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        private async Task SweepAsync(CancellationToken stoppingToken)
        {
            try
            {
                await ScanAndProcessExpiriesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // The host is shutting down mid-sweep; there is nothing to report.
            }
            catch (ObjectDisposedException) when (stoppingToken.IsCancellationRequested)
            {
                // The service provider was disposed while the sweep was still running.
            }
            catch (Exception ex)
            {
                // A logging provider can throw while the host is tearing down. If that escaped, the
                // reporting path would itself become an unhandled BackgroundService failure.
                TryLog(() => _logger.LogError(ex, "Batch expiry scanner raised an error during its sweep."));
            }
        }

        private void TryLog(Action writeLog)
        {
            try
            {
                writeLog();
            }
            catch (ObjectDisposedException)
            {
                // Logging infrastructure is already torn down; there is nowhere left to report to.
            }
        }

        private async Task ScanAndProcessExpiriesAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Automated inventory batch sweep started.");

            using var scope = _serviceScopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

            var today = DateTime.UtcNow.Date;
            var warningCutoff = today.AddDays(NearExpiryWarningDays);

            var batches = await dbContext.Batches
                .Include(b => b.Medicine)
                .Where(b => b.Status == "ACTIVE")
                .ToListAsync(stoppingToken);

            var expired = 0;
            var nearExpiry = 0;
            var shortStock = 0;

            foreach (var batch in batches)
            {
                var medicineName = batch.Medicine?.BrandName ?? "Unlinked medicine";
                var remaining = batch.RemainingQuantity > 0 ? batch.RemainingQuantity : batch.Quantity;
                var threshold = batch.LowStockThreshold > 0 ? batch.LowStockThreshold : DefaultLowStockThreshold;

                if (batch.ExpiryDate.Date <= today)
                {
                    batch.Status = "EXPIRED";
                    expired++;

                    await notificationService.CreateOrUpdateExpiryNotificationAsync(
                        batch.PharmacyId, batch.Id, batch.BatchNumber, medicineName,
                        batch.ExpiryDate, "CRITICAL", stoppingToken);
                }
                else if (batch.ExpiryDate.Date <= warningCutoff && remaining > 0)
                {
                    nearExpiry++;

                    await notificationService.CreateOrUpdateExpiryNotificationAsync(
                        batch.PharmacyId, batch.Id, batch.BatchNumber, medicineName,
                        batch.ExpiryDate, "WARNING", stoppingToken);
                }

                if (batch.ExpiryDate.Date > today && remaining <= threshold)
                {
                    shortStock++;

                    await notificationService.CreateOrUpdateStockNotificationAsync(
                        batch.PharmacyId, batch.Id, batch.BatchNumber, medicineName,
                        remaining, threshold, stoppingToken);
                }
                else if (remaining > threshold)
                {
                    await notificationService.ResolveStockNotificationsAsync(
                        batch.PharmacyId, batch.Id, stoppingToken);
                }
            }

            await dbContext.SaveChangesAsync(stoppingToken);

            _logger.LogInformation(
                "Inventory sweep complete. Expired: {ExpiredCount}, near expiry: {WarningCount}, low stock: {ShortStockCount}",
                expired, nearExpiry, shortStock);
        }
    }
}
