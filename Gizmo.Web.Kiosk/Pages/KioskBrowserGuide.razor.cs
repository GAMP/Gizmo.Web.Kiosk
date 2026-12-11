using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Gizmo.Web.Kiosk.Pages
{
    /// <summary>
    /// How to run the kiosk link in the kiosk mode of popular browsers, shown on the last page of the setup wizard.
    /// </summary>
    /// <remarks>
    /// Command lines carry the kiosk link in quotes, the link contains characters a command line would split on.
    /// </remarks>
    public abstract class KioskBrowserGuideBase : ComponentBase
    {
        [Inject] protected IJSRuntime JS { get; set; } = null!;
        [Inject] protected IStringLocalizer<Gizmo.Web.Kiosk.Resources.Resources> L { get; set; } = null!;
        [Inject] protected ILogger<KioskBrowserGuideBase> Logger { get; set; } = null!;

        /// <summary>
        /// Gets or sets the kiosk link filled into the commands.
        /// </summary>
        [Parameter, EditorRequired]
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the kiosk address IT allows the serial port for.
        /// </summary>
        [Parameter, EditorRequired]
        public string Origin { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating that the kiosk link turns the serial card reader on.
        /// </summary>
        [Parameter]
        public bool IsSerial { get; set; }

        /// <summary>
        /// Guide tab.
        /// </summary>
        protected enum GuideTab
        {
            Edge = 0,
            Chrome = 1,
            Firefox = 2,
            IPad = 3,
            Android = 4,
        }

        /// <summary>
        /// Tabs in display order.
        /// </summary>
        protected static readonly GuideTab[] Tabs = [GuideTab.Edge, GuideTab.Chrome, GuideTab.Firefox, GuideTab.IPad, GuideTab.Android];

        private const string EdgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
        private const string ChromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        private const string FirefoxPath = @"C:\Program Files\Mozilla Firefox\firefox.exe";

        /// <summary>
        /// Name of the shortcut the startup command puts in the Startup folder.
        /// </summary>
        private const string StartupShortcutName = "Gizmo kiosk.lnk";

        /// <summary>
        /// Chromium flag that accepts the server's self-signed certificate, it accepts any other certificate too.
        /// </summary>
        private const string IgnoreCertificateErrorsFlag = " --ignore-certificate-errors";

        /// <summary>
        /// Gets the shown tab.
        /// </summary>
        protected GuideTab SelectedTab { get; private set; } = GuideTab.Edge;

        /// <summary>
        /// Gets a value indicating that the server uses a self-signed certificate, off by default.
        /// </summary>
        protected bool IsSelfSigned { get; private set; }

        /// <summary>
        /// Gets the command of the last copy, null before a copy.
        /// </summary>
        protected string? CopiedCommand { get; private set; }

        /// <summary>
        /// Gets the result of the last copy, null before a copy.
        /// </summary>
        protected bool? IsCopied { get; private set; }

        private string CertificateFlag => IsSelfSigned ? IgnoreCertificateErrorsFlag : string.Empty;

        private string EdgeArguments => $"--kiosk \"{Url}\" --edge-kiosk-type=fullscreen --no-first-run{CertificateFlag}";

        private string ChromeArguments => $"--kiosk \"{Url}\"{CertificateFlag}";

        private string FirefoxArguments => $"--kiosk \"{Url}\"";

        protected string EdgeCommand => $"\"{EdgePath}\" {EdgeArguments}";

        protected string EdgeStartupCommand => GetStartupCommand(EdgePath, EdgeArguments);

        protected string ChromeWindowsCommand => $"\"{ChromePath}\" {ChromeArguments}";

        protected string ChromeStartupCommand => GetStartupCommand(ChromePath, ChromeArguments);

        protected string ChromeLinuxCommand => $"chromium {ChromeArguments}";

        protected string FirefoxWindowsCommand => $"\"{FirefoxPath}\" {FirefoxArguments}";

        protected string FirefoxStartupCommand => GetStartupCommand(FirefoxPath, FirefoxArguments);

        protected string FirefoxLinuxCommand => $"firefox {FirefoxArguments}";

        /// <summary>
        /// Gets the tab name, product names are the same in every language.
        /// </summary>
        protected static string GetTabName(GuideTab tab) => tab switch
        {
            GuideTab.Edge => "Edge",
            GuideTab.Chrome => "Chrome",
            GuideTab.Firefox => "Firefox",
            GuideTab.IPad => "iPad",
            GuideTab.Android => "Android",
            _ => tab.ToString(),
        };

        /// <summary>
        /// Gets a serial note that names the kiosk address and the serial port policies, Edge and Chrome use the same policy names.
        /// </summary>
        /// <param name="key">Resource key with placeholders {0} address, {1} usb devices policy, {2} all ports policy.</param>
        protected string GetSerialPolicyNote(string key) =>
            L[key, Origin, KioskWizardBase.SerialUsbDevicesPolicy, KioskWizardBase.SerialAllPortsPolicy];

        /// <summary>
        /// Gets the serial note that shows where Group Policy keeps the Edge serial port policies.
        /// </summary>
        protected string EdgeGroupPolicyNote => GetSerialGroupPolicyNote("Microsoft Edge", "Microsoft Edge");

        /// <summary>
        /// Gets the serial note that shows where Group Policy keeps the Chrome serial port policies.
        /// </summary>
        protected string ChromeGroupPolicyNote => GetSerialGroupPolicyNote("Google Chrome", "Google › Google Chrome");

        /// <summary>
        /// Gets the Group Policy serial note, {2} is the kiosk address.
        /// </summary>
        /// <param name="templates">Product name of the policy templates, {0}.</param>
        /// <param name="folder">Folder of the product under Administrative Templates, {1}.</param>
        private string GetSerialGroupPolicyNote(string templates, string folder) =>
            L[nameof(Gizmo.Web.Kiosk.Resources.Resources.GUIDE_SERIAL_GPO), templates, folder, Origin];

        protected void SelectTab(GuideTab tab)
        {
            SelectedTab = tab;
            CopiedCommand = null;
            IsCopied = null;
        }

        protected void OnSelfSignedChange(ChangeEventArgs args)
        {
            IsSelfSigned = args.Value is true;
            CopiedCommand = null;
            IsCopied = null;
        }

        /// <summary>
        /// Gets a PowerShell command that puts a shortcut in the Startup folder of the signed-in account.
        /// </summary>
        /// <remarks>
        /// The shortcut dialog limits the target to about 260 characters, the script sets the arguments directly.
        /// </remarks>
        private static string GetStartupCommand(string path, string arguments) =>
            $"$s = (New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Startup') + '\\{StartupShortcutName}'); " +
            $"$s.TargetPath = '{EscapePowerShell(path)}'; $s.Arguments = '{EscapePowerShell(arguments)}'; $s.Save()";

        /// <summary>
        /// Escapes a value for a single-quoted PowerShell string.
        /// </summary>
        private static string EscapePowerShell(string value) => value.Replace("'", "''");

        protected async Task CopyAsync(string command)
        {
            CopiedCommand = command;

            try
            {
                await JS.InvokeVoidAsync("navigator.clipboard.writeText", command);
                IsCopied = true;
            }
            catch (JSException ex)
            {
                //clipboard needs a secure context (https or localhost)
                Logger.LogWarning(ex, "Failed to copy the kiosk command.");
                IsCopied = false;
            }
        }
    }
}
