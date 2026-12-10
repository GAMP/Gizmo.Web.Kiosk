using Gizmo.UI.View.Services;
using Gizmo.Web.Api.Kiosk.Clients;
using Gizmo.Web.Api.Models;
using Gizmo.Web.Kiosk.Configuration;
using Gizmo.Web.Kiosk.Services;
using Gizmo.Web.Kiosk.ViewStates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Gizmo.Web.Kiosk.ViewServices
{
    /// <summary>
    /// Kiosk setup wizard service.
    /// </summary>
    /// <remarks>
    /// Steps: key, branch, modes, per-mode settings, kiosk url.<br/>
    /// Nothing is listed before the key is accepted and nothing is saved on the device, the wizard ends with the kiosk url.
    /// </remarks>
    [Register]
    public sealed class KioskWizardViewService : ViewStateServiceBase<KioskWizardViewState>
    {
        public KioskWizardViewService(
            KioskWizardViewState viewState,
            ILogger<KioskWizardViewService> logger,
            IServiceProvider serviceProvider,
            NavigationManager navigationManager,
            IJSRuntime jsRuntime,
            IStringLocalizer<Gizmo.Web.Kiosk.Resources.Resources> localizer,
            KioskKeyProvider keyProvider,
            OptionsWebApiClient optionsClient,
            BranchesWebApiClient branchesClient,
            HostLayoutGroupsWebApiClient hostLayoutGroupsClient) : base(viewState, logger, serviceProvider)
        {
            _navigationManager = navigationManager;
            _jsRuntime = jsRuntime;
            _localizer = localizer;
            _keyProvider = keyProvider;
            _optionsClient = optionsClient;
            _branchesClient = branchesClient;
            _hostLayoutGroupsClient = hostLayoutGroupsClient;
        }

        private readonly NavigationManager _navigationManager;
        private readonly IJSRuntime _jsRuntime;
        private readonly IStringLocalizer<Gizmo.Web.Kiosk.Resources.Resources> _localizer;
        private readonly KioskKeyProvider _keyProvider;
        private readonly OptionsWebApiClient _optionsClient;
        private readonly BranchesWebApiClient _branchesClient;
        private readonly HostLayoutGroupsWebApiClient _hostLayoutGroupsClient;

        private const int KeyGroupLength = 4;
        private const int KeyLength = 20;

        public void SetKey(string? value)
        {
            ViewState.Key = value;
            ViewState.ErrorMessage = null;
            RaiseViewStateChanged();
        }

        public async Task SubmitKeyAsync()
        {
            var key = NormalizeKey(ViewState.Key);
            if (key is null || ViewState.IsBusy)
                return;

            ViewState.Key = key;
            _keyProvider.Key = key;

            await RunAsync(async cancellationToken =>
            {
                //checks the key, nothing is listed before it is accepted
                await _optionsClient.GetCultureAsync(cancellationToken);

                var branches = (await _branchesClient.GetAsync(cancellationToken)).ToList();

                ViewState.Branches = branches;
                if (ViewState.BranchId is null || !branches.Any(branch => branch.Id == ViewState.BranchId))
                    ViewState.BranchId = branches.FirstOrDefault()?.Id;

                ViewState.Step = KioskWizardStep.Branch;
            });
        }

        public void SelectBranch(int branchId)
        {
            ViewState.BranchId = branchId;
            RaiseViewStateChanged();
        }

        public void SubmitBranch()
        {
            if (ViewState.BranchId is null)
                return;

            if (ViewState.Modes.Count == 0)
                ViewState.Modes = [Enum.GetValues<KioskMode>().First()];

            ViewState.ErrorMessage = null;
            ViewState.Step = KioskWizardStep.Modes;
            RaiseViewStateChanged();
        }

        public void ToggleMode(KioskMode mode)
        {
            var modes = ViewState.Modes.ToList();

            if (!modes.Remove(mode))
            {
                if (modes.Count >= KioskUrlSettings.MaxModes)
                    return;

                modes.Add(mode);
            }

            ViewState.Modes = modes;
            RaiseViewStateChanged();
        }

        public async Task SubmitModesAsync()
        {
            if (ViewState.Modes.Count == 0 || ViewState.BranchId is not int branchId || ViewState.IsBusy)
                return;

            if (!ViewState.Modes.Contains(KioskMode.Hosts))
            {
                Finish();
                return;
            }

            await RunAsync(async cancellationToken =>
            {
                var filter = new KioskHostLayoutGroupsFilter() { BranchId = branchId };
                var layouts = (await _hostLayoutGroupsClient.GetAsync(filter, cancellationToken)).ToList();

                ViewState.Layouts = layouts;
                if (ViewState.LayoutId is null || !layouts.Any(layout => layout.Id == ViewState.LayoutId))
                    ViewState.LayoutId = layouts.FirstOrDefault()?.Id;

                ViewState.Step = KioskWizardStep.Layout;
            });
        }

        public void SelectLayout(int layoutId)
        {
            ViewState.LayoutId = layoutId;
            RaiseViewStateChanged();
        }

        public void SubmitLayout()
        {
            if (ViewState.LayoutId is null)
                return;

            Finish();
        }

        public void Back()
        {
            ViewState.ErrorMessage = null;
            ViewState.Step = ViewState.Step switch
            {
                KioskWizardStep.Branch => KioskWizardStep.Key,
                KioskWizardStep.Modes => KioskWizardStep.Branch,
                KioskWizardStep.Layout => KioskWizardStep.Modes,
                KioskWizardStep.Done => ViewState.Modes.Contains(KioskMode.Hosts) ? KioskWizardStep.Layout : KioskWizardStep.Modes,
                _ => KioskWizardStep.Key,
            };
            RaiseViewStateChanged();
        }

        public async Task CopyUrlAsync()
        {
            if (ViewState.Url is null)
                return;

            try
            {
                await _jsRuntime.InvokeVoidAsync("navigator.clipboard.writeText", ViewState.Url);
                ViewState.IsCopied = true;
            }
            catch (Exception ex)
            {
                //clipboard needs a secure context (https or localhost)
                Logger.LogWarning(ex, "Failed to copy the kiosk url.");
                ViewState.IsCopied = false;
            }

            RaiseViewStateChanged();
        }

        private void Finish()
        {
            if (ViewState.BranchId is not int branchId || ViewState.Key is null)
                return;

            var layoutId = ViewState.Modes.Contains(KioskMode.Hosts) ? ViewState.LayoutId : null;
            var settings = new KioskUrlSettings(branchId, ViewState.Modes.ToList(), layoutId, ViewState.Key);

            ViewState.Url = settings.ToUrl(_navigationManager.BaseUri);
            ViewState.IsCopied = null;
            ViewState.ErrorMessage = null;
            ViewState.Step = KioskWizardStep.Done;
            RaiseViewStateChanged();
        }

        private async Task RunAsync(Func<CancellationToken, Task> action)
        {
            ViewState.IsBusy = true;
            ViewState.ErrorMessage = null;
            RaiseViewStateChanged();

            try
            {
                await action(CancellationToken.None);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Kiosk setup call failed.");

                switch (KioskApiFailure.Classify(ex))
                {
                    case KioskFailureKind.KeyRejected:
                        _keyProvider.Key = null;
                        ViewState.Step = KioskWizardStep.Key;
                        ViewState.ErrorMessage = _localizer[nameof(Gizmo.Web.Kiosk.Resources.Resources.WIZARD_KEY_REJECTED)];
                        break;
                    case KioskFailureKind.RateLimited:
                        ViewState.ErrorMessage = _localizer[nameof(Gizmo.Web.Kiosk.Resources.Resources.TOO_MANY_ATTEMPTS)];
                        break;
                    default:
                        ViewState.ErrorMessage = _localizer[nameof(Gizmo.Web.Kiosk.Resources.Resources.SERVER_UNREACHABLE)];
                        break;
                }
            }
            finally
            {
                ViewState.IsBusy = false;
                RaiseViewStateChanged();
            }
        }

        /// <summary>
        /// Upper-cases the key, removes dashes and spaces and groups a full length key by four.
        /// </summary>
        /// <returns>Normalized key, null when empty.</returns>
        private static string? NormalizeKey(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var symbols = new string(value.Where(c => c != '-' && !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            if (symbols.Length != KeyLength)
                return symbols;

            return string.Join("-", Enumerable.Range(0, KeyLength / KeyGroupLength)
                .Select(group => symbols.Substring(group * KeyGroupLength, KeyGroupLength)));
        }
    }
}
