using Gizmo.Web.Kiosk.ViewServices;
using Gizmo.Web.Kiosk.ViewStates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Gizmo.Web.Kiosk.Pages
{
    /// <summary>
    /// Kiosk shell page, shows the wizard, the state screens or the modules of the url modes.
    /// </summary>
    public abstract class KioskShellBase : ComponentBase, IAsyncDisposable
    {
        [Inject] protected KioskShellViewState ViewState { get; set; } = null!;
        [Inject] protected KioskShellViewService Service { get; set; } = null!;
        [Inject] protected IJSRuntime JS { get; set; } = null!;
        [Inject] protected IStringLocalizer<Gizmo.Web.Kiosk.Resources.Resources> L { get; set; } = null!;
        [Inject] protected ILogger<KioskShellBase> Logger { get; set; } = null!;

        /// <summary>
        /// Time without touch or key input after which the modules return to their default view.
        /// </summary>
        private const int IdleTimeoutMilliseconds = 30_000;

        private DotNetObjectReference<KioskShellBase>? _selfRef;

        protected override void OnInitialized()
        {
            ViewState.OnChange += OnViewStateChanged;
            Service.Start();
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
            {
                _selfRef = DotNetObjectReference.Create(this);

                try
                {
                    await JS.InvokeVoidAsync("registerIdleCallback", _selfRef, IdleTimeoutMilliseconds);
                }
                catch (JSException ex)
                {
                    // Without the callback the modules are not returned to their default view after idle time
                    Logger.LogWarning(ex, "Failed to register the idle callback.");
                }
            }
        }

        [JSInvokable]
        public void OnIdle()
        {
            Service.ResetModulesToDefault();
        }

        private void OnViewStateChanged(object? sender, EventArgs e)
        {
            InvokeAsync(StateHasChanged);
        }

        public async ValueTask DisposeAsync()
        {
            ViewState.OnChange -= OnViewStateChanged;

            if (_selfRef is not null)
            {
                try
                {
                    await JS.InvokeVoidAsync("unregisterIdleCallback");
                }
                catch (JSException ex)
                {
                    Logger.LogWarning(ex, "Failed to unregister the idle callback.");
                }

                _selfRef.Dispose();
                _selfRef = null;
            }
        }
    }
}
