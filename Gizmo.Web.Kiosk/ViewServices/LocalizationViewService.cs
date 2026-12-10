using System.Globalization;
using Gizmo.UI;
using Gizmo.UI.View.Services;
using Gizmo.Web.Api.Models;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Gizmo.Web.Kiosk.ViewServices
{
    /// <summary>
    /// Applies the server culture and currency settings received by the kiosk shell at start.
    /// </summary>
    [Register]
    public sealed class LocalizationViewService : ViewServiceBase
    {
        public LocalizationViewService(
            ILogger<LocalizationViewService> logger,
            IServiceProvider serviceProvider,
            IJSRuntime jsRuntime) : base(logger, serviceProvider)
        {
            _jsRuntime = jsRuntime;
        }

        private readonly IJSRuntime _jsRuntime;

        /// <summary>
        /// Applies the server culture and currency settings.
        /// </summary>
        /// <param name="model">Culture and currency settings.</param>
        /// <returns>False when the page reloads to load the server culture.</returns>
        public async Task<bool> ApplyAsync(KioskCultureModel model)
        {
            CultureInfo culture;

            var serverCulture = CreateCulture(model.DefaultCulture);
            if (serverCulture is not null)
            {
                try
                {
                    // Check if culture already set (persisted from previous load)
                    var stored = await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", "kiosk.culture");

                    if (stored != model.DefaultCulture)
                    {
                        // Persist and reload so satellite assemblies load for the new culture
                        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", "kiosk.culture", model.DefaultCulture);
                        await _jsRuntime.InvokeVoidAsync("location.reload");
                        return false;
                    }
                }
                catch (JSException ex)
                {
                    // Browser storage not available, the culture is applied without the reload
                    Logger.LogWarning(ex, "Failed to persist the server culture {culture}, applying it without reload.", model.DefaultCulture);
                }

                culture = serverCulture;
            }
            else
            {
                culture = (CultureInfo)CultureInfo.CurrentCulture.Clone();
            }

            ApplyCurrencyOverrides(culture, model);

            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            Logger.LogInformation("Culture set to {culture}.", culture.Name);

            return true;
        }

        private CultureInfo? CreateCulture(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            try
            {
                return new CultureInfo(name);
            }
            catch (CultureNotFoundException ex)
            {
                Logger.LogWarning(ex, "Unknown server culture {culture}, using browser default.", name);
                return null;
            }
        }

        /// <summary>
        /// Applies the configured currency settings, same rules as the Manager.
        /// </summary>
        private static void ApplyCurrencyOverrides(CultureInfo culture, KioskCultureModel model)
        {
            if (!string.IsNullOrEmpty(model.CurrencySymbol))
                culture.NumberFormat.CurrencySymbol = model.CurrencySymbol;

            if (!string.IsNullOrEmpty(model.CurrencyDecimalSeparator))
                culture.NumberFormat.CurrencyDecimalSeparator = model.CurrencyDecimalSeparator;

            if (model.CurrencyDecimalDigits.HasValue)
                culture.NumberFormat.CurrencyDecimalDigits = model.CurrencyDecimalDigits.Value;

            // Group separator can be a space so IsNullOrEmpty is not used
            if (model.CurrencyGroupSeparator != null)
                culture.NumberFormat.CurrencyGroupSeparator = model.CurrencyGroupSeparator;
        }
    }
}
