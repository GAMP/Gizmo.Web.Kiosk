using System.Diagnostics;
using Gizmo.UI;
using Gizmo.UI.View.States;
using Gizmo.Web.Api.Models;

namespace Gizmo.Web.Kiosk.ViewStates
{
    /// <summary>
    /// Outcome shown in the queue scan banner.
    /// </summary>
    public enum QueueScanOutcome
    {
        /// <summary>
        /// Joined the queue.
        /// </summary>
        Joined = 0,

        /// <summary>
        /// Left the queue.
        /// </summary>
        Left = 1,

        /// <summary>
        /// A host is free, no queue entry was created.
        /// </summary>
        GoNow = 2,

        /// <summary>
        /// The card number is not valid or belongs to no member.
        /// </summary>
        UnknownCard = 3,

        /// <summary>
        /// The member is banned.
        /// </summary>
        Banned = 4,

        /// <summary>
        /// The member may not log in now or within the next 30 minutes because of age login hours.
        /// </summary>
        AgeRestricted = 5,

        /// <summary>
        /// The member is logged in on a host at any location.
        /// </summary>
        AlreadyLoggedIn = 6,

        /// <summary>
        /// The member may not use any host group of the branch.
        /// </summary>
        NotAllowed = 7,

        /// <summary>
        /// The scan was rate limited.
        /// </summary>
        TooManyAttempts = 8,

        /// <summary>
        /// The scan failed.
        /// </summary>
        Failed = 9,
    }

    /// <summary>
    /// Queue scan banner.
    /// </summary>
    /// <param name="Outcome">Scan outcome.</param>
    /// <param name="Position">Queue position, set when joined.</param>
    /// <param name="EstimatedWaitTime">Estimated wait in seconds, set when joined and known.</param>
    /// <param name="HostNumber">Free host number, set for go now.</param>
    /// <param name="BanEndDate">Ban end date in UTC, set when banned with an end date.</param>
    public sealed record QueueScanBanner(QueueScanOutcome Outcome, int? Position = null, double? EstimatedWaitTime = null, int? HostNumber = null, DateTime? BanEndDate = null);

    [Register]
    public sealed class QueueViewState : ViewStateBase
    {
        /// <summary>
        /// Gets or sets entries ready to log in, shown in the go now strip.
        /// </summary>
        public IReadOnlyList<KioskWaitingLineEntryModel> ReadyEntries { get; set; } = [];

        /// <summary>
        /// Gets or sets waiting entries in queue order, shown in the list.
        /// </summary>
        public IReadOnlyList<KioskWaitingLineEntryModel> WaitingEntries { get; set; } = [];

        /// <summary>
        /// Gets or sets the number of free hosts of the branch.
        /// </summary>
        public int FreeHostCount { get; set; }

        /// <summary>
        /// Gets or sets the timestamp the current queue state was received at.
        /// </summary>
        /// <remarks>
        /// Times of the entries are counted from it until the next state arrives.
        /// </remarks>
        public long ReceivedTimestamp { get; set; }

        /// <summary>
        /// Gets seconds elapsed since the current queue state was received.
        /// </summary>
        public double ElapsedSeconds => Stopwatch.GetElapsedTime(ReceivedTimestamp).TotalSeconds;

        /// <summary>
        /// Gets or sets the number of list rows on a page.
        /// </summary>
        public int RowsPerPage { get; set; } = 1;

        /// <summary>
        /// Gets or sets the shown list page, zero based.
        /// </summary>
        public int PageIndex { get; set; }

        /// <summary>
        /// Gets or sets the number of list pages.
        /// </summary>
        public int PageCount { get; set; } = 1;

        /// <summary>
        /// Gets or sets the scan banner, null when hidden.
        /// </summary>
        public QueueScanBanner? Banner { get; set; }

        /// <summary>
        /// Gets or sets the number of characters of the card number being typed.
        /// </summary>
        public int PendingLength { get; set; }

        /// <summary>
        /// Gets or sets a value indicating that the serial card reader is on but not connected.
        /// </summary>
        public bool IsCardReaderDisconnected { get; set; }
    }
}
