using System.Text;
using Gizmo.Web.Kiosk.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Kiosk card reader.
    /// </summary>
    /// <remarks>
    /// Raises one card read event for every input source, modules do not know where a card number came from.<br/>
    /// Keyboard source: page wide key capture, a barcode reader in keyboard mode and typing on an attached keyboard are treated alike.<br/>
    /// Enter ends an entry, Backspace removes the last character, Escape clears the entry, an entry without a key for 10 seconds is discarded.<br/>
    /// Serial source: read from a serial port when the url turns the serial reader on, each scan arrives complete.
    /// </remarks>
    public sealed class KioskCardReader
    {
        public KioskCardReader(IJSRuntime jsRuntime, ILogger<KioskCardReader> logger)
        {
            _jsRuntime = jsRuntime;
            _logger = logger;
        }

        private readonly IJSRuntime _jsRuntime;
        private readonly ILogger<KioskCardReader> _logger;
        private readonly StringBuilder _pending = new();
        private DotNetObjectReference<KioskCardReader>? _selfRef;
        private CancellationTokenSource? _pendingTimeoutCancellationTokenSource;
        private KioskSerialSettings? _serialSettings;
        private bool _isStarted;

        /// <summary>
        /// Time without a key after which a half typed entry is discarded.
        /// </summary>
        private static readonly TimeSpan PendingTimeout = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Maximum length of a pending entry, keys past it are ignored.
        /// </summary>
        private const int MaxPendingLength = 256;

        /// <summary>
        /// Occurs when a card number was read, the value is the trimmed entry.
        /// </summary>
        public event EventHandler<string>? CardRead;

        /// <summary>
        /// Occurs when the length of the pending entry changes.
        /// </summary>
        public event EventHandler? PendingChanged;

        /// <summary>
        /// Occurs when the serial reader status changes.
        /// </summary>
        public event EventHandler? SerialStatusChanged;

        /// <summary>
        /// Gets the number of characters of the entry being typed.
        /// </summary>
        public int PendingLength => _pending.Length;

        /// <summary>
        /// Gets the serial reader status, null when the serial reader is off or has not reported yet.
        /// </summary>
        public KioskSerialStatus? SerialStatus { get; private set; }

        /// <summary>
        /// Starts reading.
        /// </summary>
        /// <param name="serialSettings">Serial reader settings, null when only the keyboard is read.</param>
        public async Task StartAsync(KioskSerialSettings? serialSettings)
        {
            if (_isStarted)
                return;

            _isStarted = true;
            _serialSettings = serialSettings;
            SerialStatus = null;
            _selfRef ??= DotNetObjectReference.Create(this);

            try
            {
                await _jsRuntime.InvokeVoidAsync("kioskCardReader.start", _selfRef);
            }
            catch (JSException ex)
            {
                //without the key capture no card can be typed or read by a keyboard mode reader
                _logger.LogError(ex, "Failed to start the keyboard card reader.");
            }

            //stopped or restarted while the key capture was starting
            if (serialSettings is null || !_isStarted || !ReferenceEquals(_serialSettings, serialSettings))
                return;

            try
            {
                await _jsRuntime.InvokeVoidAsync("kioskSerialReader.start", _selfRef, serialSettings.UsbVendorId, serialSettings.UsbProductId, serialSettings.BaudRate);
            }
            catch (JSException ex)
            {
                _logger.LogError(ex, "Failed to start the serial card reader.");
                SetSerialStatus(KioskSerialStatus.NotConnected);
            }
        }

        /// <summary>
        /// Stops reading and discards the pending entry.
        /// </summary>
        public async Task StopAsync()
        {
            if (!_isStarted)
                return;

            _isStarted = false;
            ClearPending();

            var serialSettings = _serialSettings;
            _serialSettings = null;
            SerialStatus = null;

            try
            {
                await _jsRuntime.InvokeVoidAsync("kioskCardReader.stop");
            }
            catch (JSException ex)
            {
                _logger.LogWarning(ex, "Failed to stop the keyboard card reader.");
            }

            if (serialSettings is null)
                return;

            try
            {
                await _jsRuntime.InvokeVoidAsync("kioskSerialReader.stop");
            }
            catch (JSException ex)
            {
                _logger.LogWarning(ex, "Failed to stop the serial card reader.");
            }
        }

        /// <summary>
        /// Called by the serial reader with one complete scan.
        /// </summary>
        /// <param name="text">Scanned text.</param>
        [JSInvokable]
        public void OnSerialData(string text)
        {
            if (!_isStarted || _serialSettings is null)
                return;

            var cardNumber = text.Trim();
            if (cardNumber.Length > 0)
                CardRead?.Invoke(this, cardNumber);
        }

        /// <summary>
        /// Called by the serial reader when its status changes.
        /// </summary>
        /// <param name="status">Status name, one of <see cref="KioskSerialStatus"/>.</param>
        [JSInvokable]
        public void OnSerialStatus(string status)
        {
            if (!_isStarted || _serialSettings is null)
                return;

            if (!Enum.TryParse<KioskSerialStatus>(status, out var serialStatus))
            {
                _logger.LogWarning("Unknown serial card reader status {status}.", status);
                return;
            }

            SetSerialStatus(serialStatus);
        }

        private void SetSerialStatus(KioskSerialStatus serialStatus)
        {
            if (SerialStatus == serialStatus)
                return;

            SerialStatus = serialStatus;
            SerialStatusChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Called by the page key capture for single characters, Enter, Backspace and Escape.
        /// </summary>
        /// <param name="key">Key value.</param>
        [JSInvokable]
        public void OnKey(string key)
        {
            if (!_isStarted)
                return;

            switch (key)
            {
                case "Enter":
                    var cardNumber = _pending.ToString().Trim();
                    ClearPending();

                    if (cardNumber.Length > 0)
                        CardRead?.Invoke(this, cardNumber);
                    return;

                case "Backspace":
                    if (_pending.Length == 0)
                        return;

                    _pending.Length--;
                    break;

                case "Escape":
                    if (_pending.Length == 0)
                        return;

                    _pending.Clear();
                    break;

                default:
                    if (key.Length != 1 || _pending.Length >= MaxPendingLength)
                        return;

                    _pending.Append(key);
                    break;
            }

            RestartPendingTimeout();
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ClearPending()
        {
            CancelPendingTimeout();

            if (_pending.Length == 0)
                return;

            _pending.Clear();
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RestartPendingTimeout()
        {
            CancelPendingTimeout();

            if (_pending.Length == 0)
                return;

            _pendingTimeoutCancellationTokenSource = new CancellationTokenSource();
            _ = DiscardPendingAfterTimeoutAsync(_pendingTimeoutCancellationTokenSource.Token);
        }

        private void CancelPendingTimeout()
        {
            _pendingTimeoutCancellationTokenSource?.Cancel();
            _pendingTimeoutCancellationTokenSource?.Dispose();
            _pendingTimeoutCancellationTokenSource = null;
        }

        private async Task DiscardPendingAfterTimeoutAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(PendingTimeout, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            ClearPending();
        }
    }
}
