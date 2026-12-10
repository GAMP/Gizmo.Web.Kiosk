using Gizmo.UI.View.States;
using Gizmo.Web.Api.Models;
using Gizmo.Web.Kiosk.Configuration;

namespace Gizmo.Web.Kiosk.ViewStates
{
    /// <summary>
    /// Kiosk setup wizard step.
    /// </summary>
    public enum KioskWizardStep
    {
        /// <summary>
        /// Kiosk key.
        /// </summary>
        Key = 0,

        /// <summary>
        /// Branch.
        /// </summary>
        Branch = 1,

        /// <summary>
        /// Modes.
        /// </summary>
        Modes = 2,

        /// <summary>
        /// Host layout of the hosts mode.
        /// </summary>
        Layout = 3,

        /// <summary>
        /// Final page with the kiosk url.
        /// </summary>
        Done = 4,
    }

    [Register]
    public sealed class KioskWizardViewState : ViewStateBase
    {
        /// <summary>
        /// Gets or sets current step.
        /// </summary>
        public KioskWizardStep Step { get; set; }

        /// <summary>
        /// Gets or sets a value indicating that a server call is running.
        /// </summary>
        public bool IsBusy { get; set; }

        /// <summary>
        /// Gets or sets the error message of current step, null when none.
        /// </summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// Gets or sets typed kiosk key.
        /// </summary>
        public string? Key { get; set; }

        /// <summary>
        /// Gets or sets branches.
        /// </summary>
        public IReadOnlyList<KioskBranchModel> Branches { get; set; } = [];

        /// <summary>
        /// Gets or sets selected branch id.
        /// </summary>
        public int? BranchId { get; set; }

        /// <summary>
        /// Gets or sets selected modes in screen order.
        /// </summary>
        public IReadOnlyList<KioskMode> Modes { get; set; } = [];

        /// <summary>
        /// Gets or sets host layouts of the selected branch.
        /// </summary>
        public IReadOnlyList<KioskHostLayoutGroupModel> Layouts { get; set; } = [];

        /// <summary>
        /// Gets or sets selected host layout id.
        /// </summary>
        public int? LayoutId { get; set; }

        /// <summary>
        /// Gets or sets the kiosk start url, set on the final step.
        /// </summary>
        public string? Url { get; set; }

        /// <summary>
        /// Gets or sets the copy result, null before the url was copied.
        /// </summary>
        public bool? IsCopied { get; set; }
    }
}
