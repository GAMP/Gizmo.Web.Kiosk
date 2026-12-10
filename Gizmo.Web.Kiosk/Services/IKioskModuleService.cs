using Gizmo.Web.Kiosk.Configuration;

namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Context the shell passes to a started module.
    /// </summary>
    /// <param name="Settings">Kiosk settings from the start url.</param>
    /// <param name="ReportResult">Reports the result of a server call to the shell, null on success.</param>
    public sealed record KioskModuleContext(KioskUrlSettings Settings, Action<Exception?> ReportResult);

    /// <summary>
    /// Kiosk module service.
    /// </summary>
    /// <remarks>
    /// Modules are started and stopped by the kiosk shell, not by route activation, so two modules can share one page.
    /// </remarks>
    public interface IKioskModuleService
    {
        /// <summary>
        /// Gets the mode served by the module.
        /// </summary>
        KioskMode Mode { get; }

        /// <summary>
        /// Starts the module.
        /// </summary>
        void Start(KioskModuleContext context);

        /// <summary>
        /// Stops the module.
        /// </summary>
        void Stop();

        /// <summary>
        /// Returns the module to its default view, called after a period without input.
        /// </summary>
        void ResetToDefault();
    }
}
