namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Thrown or reported by a module when a url setting cannot work on this device, the kiosk shows the not configured screen.
    /// </summary>
    public sealed class KioskConfigurationException : Exception
    {
        public KioskConfigurationException(string message) : base(message)
        {
        }
    }
}
