using System.Globalization;
using System.Text;

namespace Gizmo.Web.Kiosk.Configuration
{
    /// <summary>
    /// Kiosk url settings parse status.
    /// </summary>
    public enum KioskUrlSettingsStatus
    {
        /// <summary>
        /// The url carries no kiosk settings, the setup wizard is shown.
        /// </summary>
        Empty = 0,

        /// <summary>
        /// The url carries incomplete or invalid kiosk settings.
        /// </summary>
        Invalid = 1,

        /// <summary>
        /// The url carries valid kiosk settings.
        /// </summary>
        Valid = 2,
    }

    /// <summary>
    /// Serial card reader settings carried in the start url.
    /// </summary>
    /// <remarks>
    /// The port is opened with 8 data bits, 1 stop bit and no parity.
    /// </remarks>
    /// <param name="UsbVendorId">USB vendor id of the port, null to use the only allowed port.</param>
    /// <param name="UsbProductId">USB product id of the port, null to match any product of the vendor.</param>
    /// <param name="BaudRate">Baud rate.</param>
    public sealed record KioskSerialSettings(int? UsbVendorId, int? UsbProductId, int BaudRate)
    {
        /// <summary>
        /// Baud rate used when the url names none.
        /// </summary>
        public const int DefaultBaudRate = 9600;
    }

    /// <summary>
    /// Kiosk settings carried in the start url.
    /// </summary>
    /// <remarks>
    /// Settings are in the query, the key is in the fragment so it is never sent to the server as part of the url.<br/>
    /// Unknown parameters are ignored.
    /// </remarks>
    /// <param name="BranchId">Branch id.</param>
    /// <param name="Modes">Modes in screen order, one or two.</param>
    /// <param name="LayoutId">Host layout id, set when <see cref="KioskMode.Hosts"/> is one of the modes.</param>
    /// <param name="Key">Kiosk key.</param>
    /// <param name="Serial">Serial card reader settings, set when <see cref="KioskMode.Queue"/> is one of the modes and the serial reader is on.</param>
    public sealed record KioskUrlSettings(int BranchId, IReadOnlyList<KioskMode> Modes, int? LayoutId, string Key, KioskSerialSettings? Serial = null)
    {
        /// <summary>
        /// Branch parameter name.
        /// </summary>
        public const string BranchParameter = "branch";

        /// <summary>
        /// Mode parameter name.
        /// </summary>
        public const string ModeParameter = "mode";

        /// <summary>
        /// Host layout parameter name.
        /// </summary>
        public const string LayoutParameter = "layout";

        /// <summary>
        /// Serial card reader switch parameter name, 1 turns the serial reader on.
        /// </summary>
        public const string SerialParameter = "serial";

        /// <summary>
        /// Serial port usb ids parameter name, hex vendor id with an optional hex product id after a colon.
        /// </summary>
        public const string UsbParameter = "usb";

        /// <summary>
        /// Serial port baud rate parameter name.
        /// </summary>
        public const string BaudParameter = "baud";

        /// <summary>
        /// Key fragment parameter name.
        /// </summary>
        public const string KeyParameter = "key";

        /// <summary>
        /// Maximum number of modes on one screen.
        /// </summary>
        public const int MaxModes = 2;

        /// <summary>
        /// Gets the url name of a mode.
        /// </summary>
        public static string GetModeName(KioskMode mode) => mode switch
        {
            KioskMode.Hosts => "hosts",
            KioskMode.Queue => "queue",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };

        /// <summary>
        /// Parses kiosk settings from an url.
        /// </summary>
        /// <param name="uri">Absolute url.</param>
        /// <param name="settings">Parsed settings, set only when the result is <see cref="KioskUrlSettingsStatus.Valid"/>.</param>
        /// <returns>Parse status.</returns>
        public static KioskUrlSettingsStatus TryParse(string uri, out KioskUrlSettings? settings)
        {
            settings = null;

            var fragmentIndex = uri.IndexOf('#');
            var fragment = fragmentIndex >= 0 ? uri[(fragmentIndex + 1)..] : string.Empty;
            var withoutFragment = fragmentIndex >= 0 ? uri[..fragmentIndex] : uri;

            var queryIndex = withoutFragment.IndexOf('?');
            var query = queryIndex >= 0 ? withoutFragment[(queryIndex + 1)..] : string.Empty;

            var queryParameters = ParseParameters(query);
            var fragmentParameters = ParseParameters(fragment);

            queryParameters.TryGetValue(BranchParameter, out var branchValue);
            queryParameters.TryGetValue(ModeParameter, out var modeValue);
            queryParameters.TryGetValue(LayoutParameter, out var layoutValue);
            fragmentParameters.TryGetValue(KeyParameter, out var keyValue);

            if (branchValue is null && modeValue is null && layoutValue is null && keyValue is null)
                return KioskUrlSettingsStatus.Empty;

            if (!TryParseId(branchValue, out var branchId))
                return KioskUrlSettingsStatus.Invalid;

            if (string.IsNullOrWhiteSpace(keyValue))
                return KioskUrlSettingsStatus.Invalid;

            if (!TryParseModes(modeValue, out var modes))
                return KioskUrlSettingsStatus.Invalid;

            int? layoutId = null;
            if (modes.Contains(KioskMode.Hosts))
            {
                if (!TryParseId(layoutValue, out var parsedLayoutId))
                    return KioskUrlSettingsStatus.Invalid;

                layoutId = parsedLayoutId;
            }

            //serial reader settings belong to the queue mode and are ignored without it
            KioskSerialSettings? serial = null;
            if (modes.Contains(KioskMode.Queue) && queryParameters.TryGetValue(SerialParameter, out var serialValue))
            {
                if (serialValue == "1")
                {
                    queryParameters.TryGetValue(UsbParameter, out var usbValue);
                    queryParameters.TryGetValue(BaudParameter, out var baudValue);

                    if (!TryParseSerial(usbValue, baudValue, out serial))
                        return KioskUrlSettingsStatus.Invalid;
                }
                else if (serialValue != "0")
                {
                    return KioskUrlSettingsStatus.Invalid;
                }
            }

            settings = new KioskUrlSettings(branchId, modes, layoutId, keyValue.Trim(), serial);
            return KioskUrlSettingsStatus.Valid;
        }

        /// <summary>
        /// Creates the kiosk start url.
        /// </summary>
        /// <param name="baseUri">Kiosk app base url.</param>
        /// <returns>Start url.</returns>
        public string ToUrl(string baseUri)
        {
            var builder = new StringBuilder(baseUri);

            builder.Append('?').Append(BranchParameter).Append('=').Append(BranchId.ToString(CultureInfo.InvariantCulture));
            builder.Append('&').Append(ModeParameter).Append('=').Append(string.Join(",", Modes.Select(GetModeName)));

            if (LayoutId.HasValue)
                builder.Append('&').Append(LayoutParameter).Append('=').Append(LayoutId.Value.ToString(CultureInfo.InvariantCulture));

            if (Serial is not null)
            {
                builder.Append('&').Append(SerialParameter).Append("=1");

                if (Serial.UsbVendorId.HasValue)
                {
                    builder.Append('&').Append(UsbParameter).Append('=').Append(Serial.UsbVendorId.Value.ToString("X4", CultureInfo.InvariantCulture));

                    if (Serial.UsbProductId.HasValue)
                        builder.Append(':').Append(Serial.UsbProductId.Value.ToString("X4", CultureInfo.InvariantCulture));
                }

                builder.Append('&').Append(BaudParameter).Append('=').Append(Serial.BaudRate.ToString(CultureInfo.InvariantCulture));
            }

            builder.Append('#').Append(KeyParameter).Append('=').Append(Uri.EscapeDataString(Key));

            return builder.ToString();
        }

        private static Dictionary<string, string> ParseParameters(string value)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var pair in value.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var separatorIndex = pair.IndexOf('=');
                var name = separatorIndex >= 0 ? pair[..separatorIndex] : pair;
                var parameterValue = separatorIndex >= 0 ? pair[(separatorIndex + 1)..] : string.Empty;

                result[Uri.UnescapeDataString(name)] = Uri.UnescapeDataString(parameterValue);
            }

            return result;
        }

        private static bool TryParseId(string? value, out int id)
        {
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
        }

        private static bool TryParseSerial(string? usbValue, string? baudValue, out KioskSerialSettings? serial)
        {
            serial = null;

            int? vendorId = null;
            int? productId = null;

            if (usbValue is not null)
            {
                var parts = usbValue.Split(':');
                if (parts.Length > 2 || !TryParseUsbId(parts[0], out var parsedVendorId))
                    return false;

                vendorId = parsedVendorId;

                if (parts.Length == 2)
                {
                    if (!TryParseUsbId(parts[1], out var parsedProductId))
                        return false;

                    productId = parsedProductId;
                }
            }

            var baudRate = KioskSerialSettings.DefaultBaudRate;
            if (baudValue is not null && (!int.TryParse(baudValue, NumberStyles.None, CultureInfo.InvariantCulture, out baudRate) || baudRate <= 0))
                return false;

            serial = new KioskSerialSettings(vendorId, productId, baudRate);
            return true;
        }

        /// <summary>
        /// Parses a usb id of one to four hex digits.
        /// </summary>
        private static bool TryParseUsbId(string value, out int id)
        {
            id = 0;
            return value.Length is > 0 and <= 4 && int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out id);
        }

        private static bool TryParseModes(string? value, out List<KioskMode> modes)
        {
            modes = [];

            if (string.IsNullOrWhiteSpace(value))
                return false;

            foreach (var name in value.Split(',', StringSplitOptions.TrimEntries))
            {
                var mode = Enum.GetValues<KioskMode>()
                    .Cast<KioskMode?>()
                    .FirstOrDefault(m => string.Equals(GetModeName(m!.Value), name, StringComparison.OrdinalIgnoreCase));

                //unknown or repeated mode
                if (mode is null || modes.Contains(mode.Value))
                    return false;

                modes.Add(mode.Value);
            }

            return modes.Count is > 0 and <= MaxModes;
        }
    }
}
