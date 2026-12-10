using Gizmo.UI;
using Gizmo.UI.View.Services;
using Gizmo.Web.Api.Kiosk.Clients;
using Gizmo.Web.Api.Models;
using Gizmo.Web.Kiosk.Configuration;
using Gizmo.Web.Kiosk.Services;
using Gizmo.Web.Kiosk.ViewStates;
using Microsoft.Extensions.Logging;

namespace Gizmo.Web.Kiosk.ViewServices
{
    /// <summary>
    /// Host map module, started and stopped by the kiosk shell.
    /// </summary>
    [Register]
    public sealed class HostStatusViewService : ViewStateServiceBase<HostStatusViewState>, IKioskModuleService
    {
        public HostStatusViewService(
            HostStatusViewState viewState,
            ILogger<HostStatusViewService> logger,
            IServiceProvider serviceProvider,
            HostsWebApiClient hostsClient) : base(viewState, logger, serviceProvider)
        {
            _hostsClient = hostsClient;
        }

        private readonly HostsWebApiClient _hostsClient;
        private CancellationTokenSource? _streamCts;

        private static readonly TimeSpan[] RetryDelays =
        [
            TimeSpan.FromSeconds(3),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(30),
        ];

        /// <inheritdoc/>
        public KioskMode Mode => KioskMode.Hosts;

        /// <inheritdoc/>
        public void Start(KioskModuleContext context)
        {
            Stop();

            ViewState.Hosts = [];
            ViewState.MaxRow = 0;
            ViewState.MaxCol = 0;
            ViewState.SelectedHostId = null;
            ViewState.IsInitialized = null;
            RaiseViewStateChanged();

            var filter = new KioskHostStatusFilter()
            {
                BranchId = context.Settings.BranchId,
                LayoutId = context.Settings.LayoutId ?? 0,
            };

            _streamCts = new CancellationTokenSource();
            _ = RunAsync(filter, context.ReportResult, _streamCts.Token);
        }

        /// <inheritdoc/>
        public void Stop()
        {
            _streamCts?.Cancel();
            _streamCts = null;
        }

        /// <inheritdoc/>
        public void ResetToDefault()
        {
            //closes the host details card
            if (ViewState.SelectedHostId is null)
                return;

            ViewState.SelectedHostId = null;
            RaiseViewStateChanged();
        }

        private async Task RunAsync(KioskHostStatusFilter filter, Action<Exception?> reportResult, CancellationToken cancellationToken)
        {
            var attempt = 0;

            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    //full status first, also after a reconnect so changes missed while disconnected are not lost
                    var hosts = (await _hostsClient.GetStatusAsync(filter, cancellationToken)).ToList();
                    SetHosts(hosts);
                    reportResult(null);
                    attempt = 0;

                    //each stream item is the full status of a changed host
                    await foreach (var host in _hostsClient.StreamStatusAsync(filter, cancellationToken))
                        UpdateHost(host);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Host status load or stream failed.");

                    //the shell stops the module when the key is rejected or the layout does not exist
                    reportResult(ex);
                }

                var delay = RetryDelays[Math.Min(attempt, RetryDelays.Length - 1)];
                attempt++;

                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private void SetHosts(IReadOnlyList<KioskHostStatusModel> hosts)
        {
            ViewState.Hosts = hosts;
            UpdateBounds();
            ViewState.IsInitializing = false;
            ViewState.IsInitialized = true;
            RaiseViewStateChanged();
        }

        private void UpdateHost(KioskHostStatusModel host)
        {
            var hosts = ViewState.Hosts.ToList();
            var index = hosts.FindIndex(h => h.HostId == host.HostId);

            if (index >= 0)
                hosts[index] = host;
            else
                hosts.Add(host);

            ViewState.Hosts = hosts;
            UpdateBounds();
            RaiseViewStateChanged();
        }

        private void UpdateBounds()
        {
            ViewState.MaxRow = ViewState.Hosts.Count == 0 ? 0 : ViewState.Hosts.Max(h => h.Row);
            ViewState.MaxCol = ViewState.Hosts.Count == 0 ? 0 : ViewState.Hosts.Max(h => h.Column);
        }

        protected override void OnDisposing(bool isDisposing)
        {
            Stop();
            base.OnDisposing(isDisposing);
        }
    }
}
