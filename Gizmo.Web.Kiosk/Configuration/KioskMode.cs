namespace Gizmo.Web.Kiosk.Configuration
{
    /// <summary>
    /// Kiosk screen mode.
    /// </summary>
    /// <remarks>
    /// Only the modes built so far are listed.
    /// </remarks>
    public enum KioskMode
    {
        /// <summary>
        /// Host map of one host layout.
        /// </summary>
        Hosts = 0,

        /// <summary>
        /// Queue of the branch, joined and left by card scan.
        /// </summary>
        Queue = 1,
    }
}
