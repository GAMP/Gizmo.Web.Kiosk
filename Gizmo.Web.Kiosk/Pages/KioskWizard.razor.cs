using Gizmo.Web.Kiosk.Configuration;
using Gizmo.Web.Kiosk.ViewServices;
using Gizmo.Web.Kiosk.ViewStates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Gizmo.Web.Kiosk.Pages
{
    /// <summary>
    /// Kiosk setup wizard, shown when the start url carries no kiosk settings.
    /// </summary>
    public abstract class KioskWizardBase : ComponentBase, IDisposable
    {
        [Inject] protected KioskWizardViewState ViewState { get; set; } = null!;
        [Inject] protected KioskWizardViewService Service { get; set; } = null!;
        [Inject] protected IStringLocalizer<Gizmo.Web.Kiosk.Resources.Resources> L { get; set; } = null!;

        protected override void OnInitialized()
        {
            ViewState.OnChange += OnViewStateChanged;
        }

        protected void OnKeyInput(ChangeEventArgs args)
        {
            Service.SetKey(args.Value?.ToString());
        }

        protected string GetModeLabel(KioskMode mode) => mode switch
        {
            KioskMode.Hosts => L[nameof(Gizmo.Web.Kiosk.Resources.Resources.MODE_HOSTS)],
            _ => mode.ToString(),
        };

        private void OnViewStateChanged(object? sender, EventArgs e)
        {
            InvokeAsync(StateHasChanged);
        }

        public void Dispose()
        {
            ViewState.OnChange -= OnViewStateChanged;
        }
    }
}
