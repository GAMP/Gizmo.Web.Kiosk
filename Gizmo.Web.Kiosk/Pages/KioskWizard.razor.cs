using System.Globalization;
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
        [Inject] protected NavigationManager Navigation { get; set; } = null!;

        /// <summary>
        /// Baud rates offered for a serial card reader.
        /// </summary>
        protected static readonly int[] BaudRates = [9600, 19200, 38400, 57600, 115200];

        /// <summary>
        /// Edge policy that allows usb serial devices by vendor and product id for a site.
        /// </summary>
        internal const string SerialUsbDevicesPolicy = "SerialAllowUsbDevicesForUrls";

        /// <summary>
        /// Edge policy that allows all serial ports for a site.
        /// </summary>
        internal const string SerialAllPortsPolicy = "SerialAllowAllPortsForUrls";

        /// <summary>
        /// Gets the kiosk address IT allows the serial port for.
        /// </summary>
        protected string KioskOrigin => new Uri(Navigation.BaseUri).GetLeftPart(UriPartial.Authority);

        /// <summary>
        /// Gets a value indicating that the finished link turns the serial card reader on, same rule as the link builder.
        /// </summary>
        protected bool IsSerialInUrl => ViewState.Modes.Contains(KioskMode.Queue) && ViewState.UseSerial;

        protected override void OnInitialized()
        {
            ViewState.OnChange += OnViewStateChanged;
        }

        protected void OnKeyInput(ChangeEventArgs args)
        {
            Service.SetKey(args.Value?.ToString());
        }

        protected void OnUseSerialChange(ChangeEventArgs args)
        {
            Service.SetUseSerial(args.Value is true);
        }

        protected void OnBaudRateChange(ChangeEventArgs args)
        {
            if (int.TryParse(args.Value?.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var baudRate))
                Service.SetSerialBaudRate(baudRate);
        }

        /// <summary>
        /// Gets the detected port as usb ids, or the text for the only allowed port.
        /// </summary>
        protected string FormatSerialPort()
        {
            if (ViewState.SerialUsbVendorId is not int vendorId)
                return L[nameof(Gizmo.Web.Kiosk.Resources.Resources.WIZARD_SERIAL_ANY_PORT)];

            return ViewState.SerialUsbProductId is int productId
                ? string.Create(CultureInfo.InvariantCulture, $"{vendorId:X4}:{productId:X4}")
                : string.Create(CultureInfo.InvariantCulture, $"{vendorId:X4}");
        }

        /// <summary>
        /// Gets the hint with what IT needs to allow the detected usb port for the kiosk address.
        /// </summary>
        protected string FormatUsbPolicyHint(int vendorId, int? productId)
        {
            return L[nameof(Gizmo.Web.Kiosk.Resources.Resources.WIZARD_SERIAL_POLICY_USB),
                KioskOrigin,
                SerialUsbDevicesPolicy,
                FormatUsbId(vendorId),
                productId is int id ? FormatUsbId(id) : "–"];
        }

        /// <summary>
        /// Formats a usb id in hex and decimal, device tools show hex while policy editors may ask for either.
        /// </summary>
        private static string FormatUsbId(int id)
        {
            return string.Create(CultureInfo.InvariantCulture, $"0x{id:X4} ({id})");
        }

        protected string GetModeLabel(KioskMode mode) => mode switch
        {
            KioskMode.Hosts => L[nameof(Gizmo.Web.Kiosk.Resources.Resources.MODE_HOSTS)],
            KioskMode.Queue => L[nameof(Gizmo.Web.Kiosk.Resources.Resources.MODE_QUEUE)],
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
