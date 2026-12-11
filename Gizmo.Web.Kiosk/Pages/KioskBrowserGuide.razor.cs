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
        /// Gets the shown tab.
        /// </summary>
        protected GuideTab SelectedTab { get; private set; } = GuideTab.Edge;

        /// <summary>
        /// Gets the command of the last copy, null before a copy.
        /// </summary>
        protected string? CopiedCommand { get; private set; }

        /// <summary>
        /// Gets the result of the last copy, null before a copy.
        /// </summary>
        protected bool? IsCopied { get; private set; }

        protected string EdgeCommand => $"\"{EdgePath}\" --kiosk \"{Url}\" --edge-kiosk-type=fullscreen --no-first-run";

        protected string ChromeWindowsCommand => $"\"{ChromePath}\" --kiosk \"{Url}\"";

        protected string ChromeLinuxCommand => $"chromium --kiosk \"{Url}\"";

        protected string FirefoxWindowsCommand => $"\"{FirefoxPath}\" --kiosk \"{Url}\"";

        protected string FirefoxLinuxCommand => $"firefox --kiosk \"{Url}\"";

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

        protected void SelectTab(GuideTab tab)
        {
            SelectedTab = tab;
            CopiedCommand = null;
            IsCopied = null;
        }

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
