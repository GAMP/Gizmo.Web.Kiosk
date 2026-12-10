using Gizmo.UI;
using Gizmo.UI.View.States;
using Gizmo.Web.Api.Models;

namespace Gizmo.Web.Kiosk.ViewStates
{
    [Register]
    public sealed class HostStatusViewState : ViewStateBase
    {
        public IReadOnlyList<KioskHostStatusModel> Hosts { get; set; } = [];
        public int MaxRow { get; set; }
        public int MaxCol { get; set; }
        public int? SelectedHostId { get; set; }
    }
}
