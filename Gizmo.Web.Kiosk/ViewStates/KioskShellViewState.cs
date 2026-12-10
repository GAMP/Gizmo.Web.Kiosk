using Gizmo.UI.View.States;
using Gizmo.Web.Kiosk.Configuration;
using Gizmo.Web.Kiosk.Services;

namespace Gizmo.Web.Kiosk.ViewStates
{
    /// <summary>
    /// Kiosk shell stage.
    /// </summary>
    public enum KioskShellStage
    {
        /// <summary>
        /// Checking the key and applying the culture.
        /// </summary>
        Starting = 0,

        /// <summary>
        /// No settings in the url, the setup wizard is shown.
        /// </summary>
        Wizard = 1,

        /// <summary>
        /// The url settings are invalid or point to something that does not exist.
        /// </summary>
        NotConfigured = 2,

        /// <summary>
        /// The kiosk key was rejected, the key is checked again periodically.
        /// </summary>
        OutOfService = 3,

        /// <summary>
        /// Modules are running.
        /// </summary>
        Running = 4,
    }

    [Register]
    public sealed class KioskShellViewState : ViewStateBase
    {
        /// <summary>
        /// Gets or sets current stage.
        /// </summary>
        public KioskShellStage Stage { get; set; }

        /// <summary>
        /// Gets or sets settings from the start url, null when the url carries no valid settings.
        /// </summary>
        public KioskUrlSettings? Settings { get; set; }

        /// <summary>
        /// Gets or sets the connection banner, null when hidden.
        /// </summary>
        /// <remarks>
        /// Only <see cref="KioskFailureKind.Connection"/> and <see cref="KioskFailureKind.RateLimited"/> are shown in the banner.
        /// </remarks>
        public KioskFailureKind? Banner { get; set; }
    }
}
