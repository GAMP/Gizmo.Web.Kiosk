using Gizmo.UI.View.Services;
using Gizmo.Web.Api.Kiosk.Clients;
using Gizmo.Web.Kiosk.Configuration;
using Gizmo.Web.Kiosk.Services;
using Gizmo.Web.Kiosk.ViewStates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Gizmo.Web.Kiosk.ViewServices
{
    /// <summary>
    /// Kiosk shell service.
    /// </summary>
    /// <remarks>
    /// Reads the settings from the start url, checks the key, applies the server culture and starts the modules of the url modes.
    /// </remarks>
    [Register]
    public sealed class KioskShellViewService : ViewStateServiceBase<KioskShellViewState>
    {
        public KioskShellViewService(
            KioskShellViewState viewState,
            ILogger<KioskShellViewService> logger,
            IServiceProvider serviceProvider,
            NavigationManager navigationManager,
            KioskKeyProvider keyProvider,
            OptionsWebApiClient optionsClient,
            LocalizationViewService localizationService,
            IEnumerable<IKioskModuleService> modules) : base(viewState, logger, serviceProvider)
        {
            _navigationManager = navigationManager;
            _keyProvider = keyProvider;
            _optionsClient = optionsClient;
            _localizationService = localizationService;
            _modules = modules.ToList();
        }

        private readonly NavigationManager _navigationManager;
        private readonly KioskKeyProvider _keyProvider;
        private readonly OptionsWebApiClient _optionsClient;
        private readonly LocalizationViewService _localizationService;
        private readonly IReadOnlyList<IKioskModuleService> _modules;
        private readonly List<IKioskModuleService> _runningModules = [];
        private CancellationTokenSource? _startCancellationTokenSource;
        private bool _isStarted;

        /// <summary>
        /// Delay between key checks while out of service, also used after a rate limited key check.
        /// </summary>
        private static readonly TimeSpan KeyCheckDelay = TimeSpan.FromSeconds(60);

        private static readonly TimeSpan[] RetryDelays =
        [
            TimeSpan.FromSeconds(3),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(30),
        ];

        /// <summary>
        /// Starts the kiosk from the current url, called once by the shell page.
        /// </summary>
        public void Start()
        {
            if (_isStarted)
                return;

            _isStarted = true;

            var status = KioskUrlSettings.TryParse(_navigationManager.Uri, out var settings);

            if (status == KioskUrlSettingsStatus.Valid && settings is not null)
            {
                ViewState.Settings = settings;
                ViewState.Stage = KioskShellStage.Starting;
                _keyProvider.Key = settings.Key;
                BeginStart(TimeSpan.Zero);
            }
            else
            {
                ViewState.Stage = status == KioskUrlSettingsStatus.Empty ? KioskShellStage.Wizard : KioskShellStage.NotConfigured;
            }

            RaiseViewStateChanged();
        }

        /// <summary>
        /// Returns every running module to its default view.
        /// </summary>
        public void ResetModulesToDefault()
        {
            foreach (var module in _runningModules)
                module.ResetToDefault();
        }

        private void BeginStart(TimeSpan initialDelay)
        {
            _startCancellationTokenSource?.Cancel();
            _startCancellationTokenSource = new CancellationTokenSource();
            _ = StartAsync(initialDelay, _startCancellationTokenSource.Token);
        }

        private async Task StartAsync(TimeSpan initialDelay, CancellationToken cancellationToken)
        {
            var attempt = 0;
            var delay = initialDelay;

            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if (delay > TimeSpan.Zero)
                        await Task.Delay(delay, cancellationToken);

                    //any successful reply means the key was accepted
                    var culture = await _optionsClient.GetCultureAsync(cancellationToken);

                    //the page reloads to load the server culture
                    if (!await _localizationService.ApplyAsync(culture))
                        return;

                    ViewState.Banner = null;
                    StartModules();
                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Kiosk start failed.");

                    switch (KioskApiFailure.Classify(ex))
                    {
                        case KioskFailureKind.KeyRejected:
                            ViewState.Stage = KioskShellStage.OutOfService;
                            ViewState.Banner = null;
                            delay = KeyCheckDelay;
                            break;
                        case KioskFailureKind.NotConfigured:
                            ViewState.Stage = KioskShellStage.NotConfigured;
                            ViewState.Banner = null;
                            RaiseViewStateChanged();
                            return;
                        case KioskFailureKind.RateLimited:
                            ViewState.Banner = KioskFailureKind.RateLimited;
                            delay = KeyCheckDelay;
                            break;
                        default:
                            ViewState.Banner = KioskFailureKind.Connection;
                            delay = RetryDelays[Math.Min(attempt, RetryDelays.Length - 1)];
                            attempt++;
                            break;
                    }

                    RaiseViewStateChanged();
                }
            }
        }

        private void StartModules()
        {
            var settings = ViewState.Settings;
            if (settings is null)
                return;

            ViewState.Stage = KioskShellStage.Running;

            var context = new KioskModuleContext(settings, ReportModuleResult);

            foreach (var mode in settings.Modes)
            {
                var module = _modules.FirstOrDefault(m => m.Mode == mode);
                if (module is null)
                {
                    Logger.LogError("No module registered for mode {mode}.", mode);
                    continue;
                }

                _runningModules.Add(module);
                module.Start(context);
            }

            RaiseViewStateChanged();
        }

        private void StopModules()
        {
            foreach (var module in _runningModules)
                module.Stop();

            _runningModules.Clear();
        }

        private void ReportModuleResult(Exception? exception)
        {
            //modules may still report after they were stopped
            if (ViewState.Stage != KioskShellStage.Running)
                return;

            if (exception is null)
            {
                if (ViewState.Banner is null)
                    return;

                ViewState.Banner = null;
                RaiseViewStateChanged();
                return;
            }

            switch (KioskApiFailure.Classify(exception))
            {
                case KioskFailureKind.KeyRejected:
                    StopModules();
                    ViewState.Stage = KioskShellStage.OutOfService;
                    ViewState.Banner = null;
                    BeginStart(KeyCheckDelay);
                    break;
                case KioskFailureKind.NotConfigured:
                    StopModules();
                    ViewState.Stage = KioskShellStage.NotConfigured;
                    ViewState.Banner = null;
                    break;
                case KioskFailureKind.RateLimited:
                    ViewState.Banner = KioskFailureKind.RateLimited;
                    break;
                default:
                    ViewState.Banner = KioskFailureKind.Connection;
                    break;
            }

            RaiseViewStateChanged();
        }

        protected override void OnDisposing(bool isDisposing)
        {
            _startCancellationTokenSource?.Cancel();
            _startCancellationTokenSource = null;
            StopModules();
            base.OnDisposing(isDisposing);
        }
    }
}
