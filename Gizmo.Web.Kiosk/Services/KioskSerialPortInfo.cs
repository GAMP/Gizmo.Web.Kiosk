namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Serial port picked in the browser's port picker.
    /// </summary>
    public sealed class KioskSerialPortInfo
    {
        /// <summary>
        /// Gets or sets the usb vendor id, null for a port without usb ids.
        /// </summary>
        public int? UsbVendorId { get; set; }

        /// <summary>
        /// Gets or sets the usb product id, null for a port without usb ids.
        /// </summary>
        public int? UsbProductId { get; set; }
    }
}
