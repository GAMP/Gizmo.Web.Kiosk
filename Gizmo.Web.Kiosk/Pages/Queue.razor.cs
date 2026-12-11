using System.Globalization;
using Gizmo.Web.Api.Models;
using Gizmo.Web.Kiosk.ViewServices;
using Gizmo.Web.Kiosk.ViewStates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Gizmo.Web.Kiosk.Pages
{
    /// <summary>
    /// Queue module page.
    /// </summary>
    public abstract class QueueBase : ComponentBase, IAsyncDisposable
    {
        [Inject] protected QueueViewState ViewState { get; set; } = null!;
        [Inject] protected QueueViewService Service { get; set; } = null!;
        [Inject] protected IJSRuntime JS { get; set; } = null!;
        [Inject] protected IStringLocalizer<Gizmo.Web.Kiosk.Resources.Resources> L { get; set; } = null!;
        [Inject] protected ILogger<QueueBase> Logger { get; set; } = null!;

        /// <summary>
        /// Height of a list row, same as the queue row height in app.css.
        /// </summary>
        protected const int RowHeightPx = 56;

        /// <summary>
        /// Maximum number of dots shown for the card number being typed.
        /// </summary>
        protected const int MaxPendingDots = 64;

        /// <summary>
        /// Text shown for an unknown value.
        /// </summary>
        protected const string Dash = "–";

        private DotNetObjectReference<QueueBase>? _selfRef;
        private int? _sizeObserverId;

        /// <summary>
        /// List body, its height sets the rows per page.
        /// </summary>
        protected ElementReference ListBody;

        protected override void OnInitialized()
        {
            ViewState.OnChange += OnViewStateChanged;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender)
                return;

            _selfRef = DotNetObjectReference.Create(this);

            try
            {
                _sizeObserverId = await JS.InvokeAsync<int>("observeElementSize", ListBody, _selfRef, nameof(OnListSizeChanged));

                //disposed while the observer was being added, DisposeAsync had no id to remove
                if (_selfRef is null)
                {
                    await JS.InvokeVoidAsync("unobserveElementSize", _sizeObserverId);
                    _sizeObserverId = null;
                }
            }
            catch (JSException ex)
            {
                //without the size the list shows one row per page
                Logger.LogWarning(ex, "Failed to observe the queue list size.");
            }
        }

        [JSInvokable]
        public void OnListSizeChanged(int width, int height)
        {
            Service.SetRowsPerPage(height / RowHeightPx);
        }

        /// <summary>
        /// Gets the list rows of the shown page.
        /// </summary>
        protected IEnumerable<KioskWaitingLineEntryModel> GetPageEntries()
        {
            return ViewState.WaitingEntries
                .Skip(ViewState.PageIndex * ViewState.RowsPerPage)
                .Take(ViewState.RowsPerPage);
        }

        /// <summary>
        /// Time waited, counted up locally since the queue state arrived.
        /// </summary>
        protected string FormatWaited(KioskWaitingLineEntryModel entry)
        {
            return FormatDuration(entry.WaitedTime + ViewState.ElapsedSeconds, roundUp: false);
        }

        /// <summary>
        /// Estimated wait, counted down locally since the queue state arrived, a dash when unknown.
        /// </summary>
        protected string FormatEstimate(double? estimatedWaitTime)
        {
            if (estimatedWaitTime is not double seconds)
                return Dash;

            var left = Math.Max(0, seconds - ViewState.ElapsedSeconds);
            return L[nameof(Gizmo.Web.Kiosk.Resources.Resources.QUEUE_ESTIMATE), FormatDuration(left, roundUp: true)].Value;
        }

        /// <summary>
        /// Time left to log in, counted down locally since the queue state arrived, null when the line has no timeout.
        /// </summary>
        protected double? GetReadyTimeLeft(KioskWaitingLineEntryModel entry)
        {
            if (entry.ReadyTimeLeft is not double seconds)
                return null;

            return Math.Max(0, seconds - ViewState.ElapsedSeconds);
        }

        /// <summary>
        /// Gets if the turn of a ready entry has passed.
        /// </summary>
        protected bool IsTurnPassed(KioskWaitingLineEntryModel entry)
        {
            return entry.IsReadyTimedOut || GetReadyTimeLeft(entry) == 0;
        }

        protected static string FormatCountdown(double seconds)
        {
            var time = TimeSpan.FromSeconds(Math.Ceiling(seconds));
            return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
        }

        protected static string FormatNumber(int? value)
        {
            return value?.ToString(CultureInfo.CurrentCulture) ?? Dash;
        }

        /// <summary>
        /// Gets the scan banner title and optional second line.
        /// </summary>
        protected (string Title, string? Text) GetBannerText(QueueScanBanner banner)
        {
            switch (banner.Outcome)
            {
                case QueueScanOutcome.Joined:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_JOINED), FormatNumber(banner.Position)].Value,
                        L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_ESTIMATE), FormatBannerEstimate(banner.EstimatedWaitTime)].Value);
                case QueueScanOutcome.Left:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_LEFT)].Value, null);
                case QueueScanOutcome.GoNow:
                    return banner.HostNumber.HasValue
                        ? (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_GO_NOW), FormatNumber(banner.HostNumber)].Value, null)
                        : (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.QUEUE_GO_NOW)].Value, null);
                case QueueScanOutcome.UnknownCard:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_UNKNOWN_CARD)].Value, null);
                case QueueScanOutcome.Banned:
                    return banner.BanEndDate.HasValue
                        ? (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_BANNED), banner.BanEndDate.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)].Value, null)
                        : (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_BANNED_NO_END)].Value, null);
                case QueueScanOutcome.AgeRestricted:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_AGE_RESTRICTED)].Value, null);
                case QueueScanOutcome.AlreadyLoggedIn:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_ALREADY_LOGGED_IN)].Value, null);
                case QueueScanOutcome.NotAllowed:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_NOT_ALLOWED)].Value, null);
                case QueueScanOutcome.TooManyAttempts:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.TOO_MANY_ATTEMPTS)].Value, null);
                default:
                    return (L[nameof(Gizmo.Web.Kiosk.Resources.Resources.SCAN_FAILED)].Value, null);
            }
        }

        /// <summary>
        /// Gets the scan banner look, success, neutral or refused.
        /// </summary>
        protected static string GetBannerClass(QueueScanBanner banner) => banner.Outcome switch
        {
            QueueScanOutcome.Joined or QueueScanOutcome.GoNow => "queue-banner--success",
            QueueScanOutcome.Left => "queue-banner--neutral",
            _ => "queue-banner--refused",
        };

        private string FormatBannerEstimate(double? estimatedWaitTime)
        {
            if (estimatedWaitTime is not double seconds)
                return Dash;

            return L[nameof(Gizmo.Web.Kiosk.Resources.Resources.QUEUE_ESTIMATE), FormatDuration(seconds, roundUp: true)].Value;
        }

        /// <summary>
        /// Formats a duration in whole minutes the same way as the host map.
        /// </summary>
        private static string FormatDuration(double seconds, bool roundUp)
        {
            var minutes = roundUp ? Math.Ceiling(seconds / 60) : Math.Floor(seconds / 60);
            var time = TimeSpan.FromMinutes(Math.Max(0, minutes));

            return time.TotalHours >= 1
                ? $"{(int)time.TotalHours}h {time.Minutes}m"
                : $"{(int)time.TotalMinutes}m";
        }

        private void OnViewStateChanged(object? sender, EventArgs e)
        {
            InvokeAsync(StateHasChanged);
        }

        public async ValueTask DisposeAsync()
        {
            ViewState.OnChange -= OnViewStateChanged;

            if (_sizeObserverId is int sizeObserverId)
            {
                try
                {
                    await JS.InvokeVoidAsync("unobserveElementSize", sizeObserverId);
                }
                catch (JSException ex)
                {
                    Logger.LogWarning(ex, "Failed to stop observing the queue list size.");
                }

                _sizeObserverId = null;
            }

            _selfRef?.Dispose();
            _selfRef = null;
        }
    }
}
