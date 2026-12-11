namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Serial card reader status.
    /// </summary>
    public enum KioskSerialStatus
    {
        /// <summary>
        /// The port is open and read.
        /// </summary>
        Connected = 0,

        /// <summary>
        /// No matching port is allowed and plugged in, or the port could not be opened, retried automatically.
        /// </summary>
        NotConnected = 1,

        /// <summary>
        /// The browser has no serial port access, it needs Chrome or Edge over https.
        /// </summary>
        Unsupported = 2,

        /// <summary>
        /// Several ports are allowed and the url names none of them.
        /// </summary>
        Ambiguous = 3,
    }
}
