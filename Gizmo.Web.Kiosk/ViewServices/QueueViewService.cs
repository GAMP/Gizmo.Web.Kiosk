using System.Diagnostics;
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
    /// Queue module, started and stopped by the kiosk shell.
    /// </summary>
    /// <remarks>
    /// Shows the queue of the url branch and joins or leaves it by card scan.<br/>
    /// Card reading is active only while the module runs.
    /// </remarks>
    [Register]
    public sealed class QueueViewService : ViewStateServiceBase<QueueViewState>, IKioskModuleService
    {
        public QueueViewService(
            QueueViewState viewState,
            ILogger<QueueViewService> logger,
            IServiceProvider serviceProvider,
            WaitingLinesWebApiClient waitingLinesClient,
            KioskCardReader cardReader) : base(viewState, logger, serviceProvider)
        {
            _waitingLinesClient = waitingLinesClient;
            _cardReader = cardReader;
        }

        private readonly WaitingLinesWebApiClient _waitingLinesClient;
        private readonly KioskCardReader _cardReader;
        private readonly SemaphoreSlim _scanLock = new(1, 1);
        private readonly HashSet<string> _pendingCardNumbers = [];
        private readonly Dictionary<string, long> _recentCardNumbers = [];
        private KioskModuleContext? _context;
        private CancellationTokenSource? _runCancellationTokenSource;
        private long _bannerTimestamp;
        private long _pageTimestamp;

        /// <summary>
        /// Maximum card number length, same as the server.
        /// </summary>
        private const int MaxCardNumberLength = 64;

        /// <summary>
        /// Time the scan banner is shown.
        /// </summary>
        private static readonly TimeSpan BannerTime = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Time after a result during which the same card is ignored, a double scan would otherwise join and leave.
        /// </summary>
        private static readonly TimeSpan RepeatScanTime = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Time a list page is shown.
        /// </summary>
        private static readonly TimeSpan PageTime = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Interval of the local time counting.
        /// </summary>
        private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

        private static readonly TimeSpan[] RetryDelays =
        [
            TimeSpan.FromSeconds(3),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(30),
        ];

        /// <inheritdoc/>
        public KioskMode Mode => KioskMode.Queue;

        /// <inheritdoc/>
        public void Start(KioskModuleContext context)
        {
            Stop();

            _context = context;

            ViewState.ReadyEntries = [];
            ViewState.WaitingEntries = [];
            ViewState.FreeHostCount = 0;
            ViewState.ReceivedTimestamp = Stopwatch.GetTimestamp();
            ViewState.PageIndex = 0;
            ViewState.PageCount = 1;
            ViewState.Banner = null;
            ViewState.PendingLength = 0;
            ViewState.IsCardReaderDisconnected = false;
            ViewState.IsInitialized = null;
            RaiseViewStateChanged();

            _pageTimestamp = Stopwatch.GetTimestamp();

            var filter = new KioskWaitingLineStateFilter()
            {
                BranchId = context.Settings.BranchId,
            };

            _runCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _runCancellationTokenSource.Token;

            _cardReader.CardRead += OnCardRead;
            _cardReader.PendingChanged += OnPendingChanged;
            _cardReader.SerialStatusChanged += OnSerialStatusChanged;
            _ = _cardReader.StartAsync(context.Settings.Serial);

            _ = RunAsync(filter, context.ReportResult, cancellationToken);
            _ = TickAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public void Stop()
        {
            if (_runCancellationTokenSource is null)
                return;

            _runCancellationTokenSource.Cancel();
            _runCancellationTokenSource = null;
            _context = null;

            _cardReader.CardRead -= OnCardRead;
            _cardReader.PendingChanged -= OnPendingChanged;
            _cardReader.SerialStatusChanged -= OnSerialStatusChanged;
            _ = _cardReader.StopAsync();

            _pendingCardNumbers.Clear();
            _recentCardNumbers.Clear();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The queue has no view to return from, its pages turn by themselves.
        /// </remarks>
        public void ResetToDefault()
        {
        }

        /// <summary>
        /// Sets the number of list rows that fit on a page, called by the queue page when its list size changes.
        /// </summary>
        public void SetRowsPerPage(int rowsPerPage)
        {
            rowsPerPage = Math.Max(1, rowsPerPage);
            if (ViewState.RowsPerPage == rowsPerPage)
                return;

            ViewState.RowsPerPage = rowsPerPage;
            UpdatePages();
            RaiseViewStateChanged();
        }

        private async Task RunAsync(KioskWaitingLineStateFilter filter, Action<Exception?> reportResult, CancellationToken cancellationToken)
        {
            var attempt = 0;

            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    //full state first, also after a reconnect, the stream sends nothing on connect
                    var state = await _waitingLinesClient.GetStateAsync(filter, cancellationToken);
                    SetState(state);
                    reportResult(null);
                    attempt = 0;

                    //each stream item is the full state of the queue
                    await foreach (var item in _waitingLinesClient.StreamStateAsync(filter, cancellationToken))
                        SetState(item);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Queue load or stream failed.");

                    //the shell stops the module when the key is rejected or the branch does not exist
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

        private async Task TickAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var timer = new PeriodicTimer(TickInterval);

                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    if (ViewState.Banner is not null && Stopwatch.GetElapsedTime(_bannerTimestamp) >= BannerTime)
                        ViewState.Banner = null;

                    if (ViewState.PageCount > 1 && Stopwatch.GetElapsedTime(_pageTimestamp) >= PageTime)
                    {
                        ViewState.PageIndex = (ViewState.PageIndex + 1) % ViewState.PageCount;
                        _pageTimestamp = Stopwatch.GetTimestamp();
                    }

                    //shown times are counted locally between queue states
                    RaiseViewStateChanged();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void SetState(KioskWaitingLineStateModel state)
        {
            var entries = state.Entries.ToList();

            ViewState.ReadyEntries = entries.Where(entry => entry.IsReady).ToList();
            ViewState.WaitingEntries = entries.Where(entry => !entry.IsReady).ToList();
            ViewState.FreeHostCount = state.FreeHostCount;
            ViewState.ReceivedTimestamp = Stopwatch.GetTimestamp();
            UpdatePages();
            ViewState.IsInitializing = false;
            ViewState.IsInitialized = true;
            RaiseViewStateChanged();
        }

        private void UpdatePages()
        {
            var rowsPerPage = Math.Max(1, ViewState.RowsPerPage);
            ViewState.PageCount = Math.Max(1, (ViewState.WaitingEntries.Count + rowsPerPage - 1) / rowsPerPage);

            //the shown page stays while it exists
            if (ViewState.PageIndex >= ViewState.PageCount)
            {
                ViewState.PageIndex = 0;
                _pageTimestamp = Stopwatch.GetTimestamp();
            }
        }

        private void OnPendingChanged(object? sender, EventArgs e)
        {
            ViewState.PendingLength = _cardReader.PendingLength;
            RaiseViewStateChanged();
        }

        private void OnCardRead(object? sender, string cardNumber)
        {
            _ = ScanAsync(cardNumber);
        }

        private void OnSerialStatusChanged(object? sender, EventArgs e)
        {
            var context = _context;
            if (context is null)
                return;

            switch (_cardReader.SerialStatus)
            {
                case KioskSerialStatus.Unsupported:
                    //the url asks for a serial reader this browser can never open
                    Logger.LogWarning("Serial card reader is not supported by this browser.");
                    context.ReportResult(new KioskConfigurationException("Serial card reader is not supported by this browser."));
                    return;
                case KioskSerialStatus.Ambiguous:
                    Logger.LogWarning("Several serial ports are allowed and the url names none of them.");
                    context.ReportResult(new KioskConfigurationException("Several serial ports are allowed and the url names none of them."));
                    return;
            }

            //keyboard reading keeps working, the reader reconnects by itself
            var isDisconnected = _cardReader.SerialStatus == KioskSerialStatus.NotConnected;
            if (ViewState.IsCardReaderDisconnected == isDisconnected)
                return;

            ViewState.IsCardReaderDisconnected = isDisconnected;
            RaiseViewStateChanged();
        }

        private async Task ScanAsync(string cardNumber)
        {
            var context = _context;
            var runCancellationTokenSource = _runCancellationTokenSource;
            if (context is null || runCancellationTokenSource is null)
                return;

            var cancellationToken = runCancellationTokenSource.Token;

            RemoveExpiredRecentCardNumbers();

            //the same card is ignored while its scan runs and for a while after its result
            if (_pendingCardNumbers.Contains(cardNumber) || _recentCardNumbers.ContainsKey(cardNumber))
                return;

            //same check as the server, an invalid entry is not sent
            if (cardNumber.Length > MaxCardNumberLength || !cardNumber.All(char.IsLetterOrDigit))
            {
                _recentCardNumbers[cardNumber] = Stopwatch.GetTimestamp();
                ShowBanner(new QueueScanBanner(QueueScanOutcome.UnknownCard));
                return;
            }

            _pendingCardNumbers.Add(cardNumber);

            try
            {
                //scans are handled one at a time in the order read
                await _scanLock.WaitAsync(cancellationToken);

                try
                {
                    var model = new KioskWaitingLineScanModel()
                    {
                        BranchId = context.Settings.BranchId,
                        CardNumber = cardNumber,
                    };

                    var result = await _waitingLinesClient.ScanAsync(model, cancellationToken);

                    _recentCardNumbers[cardNumber] = Stopwatch.GetTimestamp();
                    ShowBanner(ToBanner(result));
                }
                finally
                {
                    _scanLock.Release();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Queue scan failed.");

                switch (KioskApiFailure.Classify(ex))
                {
                    case KioskFailureKind.KeyRejected:
                    case KioskFailureKind.NotConfigured:
                        //the shell stops the module
                        context.ReportResult(ex);
                        break;
                    case KioskFailureKind.RateLimited:
                        ShowBanner(new QueueScanBanner(QueueScanOutcome.TooManyAttempts));
                        break;
                    default:
                        ShowBanner(new QueueScanBanner(QueueScanOutcome.Failed));
                        break;
                }
            }
            finally
            {
                _pendingCardNumbers.Remove(cardNumber);
            }
        }

        private void RemoveExpiredRecentCardNumbers()
        {
            foreach (var cardNumber in _recentCardNumbers.Where(pair => Stopwatch.GetElapsedTime(pair.Value) >= RepeatScanTime).Select(pair => pair.Key).ToList())
                _recentCardNumbers.Remove(cardNumber);
        }

        private void ShowBanner(QueueScanBanner banner)
        {
            //modules may still finish a scan after they were stopped
            if (_context is null)
                return;

            ViewState.Banner = banner;
            _bannerTimestamp = Stopwatch.GetTimestamp();
            RaiseViewStateChanged();
        }

        private static QueueScanBanner ToBanner(KioskWaitingLineScanResultModel result) => result.Result switch
        {
            KioskWaitingLineScanResult.Joined => new QueueScanBanner(QueueScanOutcome.Joined, Position: result.Position, EstimatedWaitTime: result.EstimatedWaitTime),
            KioskWaitingLineScanResult.Left => new QueueScanBanner(QueueScanOutcome.Left),
            KioskWaitingLineScanResult.GoNow => new QueueScanBanner(QueueScanOutcome.GoNow, HostNumber: result.HostNumber),
            KioskWaitingLineScanResult.UnknownCard => new QueueScanBanner(QueueScanOutcome.UnknownCard),
            KioskWaitingLineScanResult.Banned => new QueueScanBanner(QueueScanOutcome.Banned, BanEndDate: result.BanEndDate),
            KioskWaitingLineScanResult.AgeRestricted => new QueueScanBanner(QueueScanOutcome.AgeRestricted),
            KioskWaitingLineScanResult.AlreadyLoggedIn => new QueueScanBanner(QueueScanOutcome.AlreadyLoggedIn),
            KioskWaitingLineScanResult.NotAllowed => new QueueScanBanner(QueueScanOutcome.NotAllowed),
            _ => new QueueScanBanner(QueueScanOutcome.Failed),
        };

        protected override void OnDisposing(bool isDisposing)
        {
            Stop();
            base.OnDisposing(isDisposing);
        }
    }
}
