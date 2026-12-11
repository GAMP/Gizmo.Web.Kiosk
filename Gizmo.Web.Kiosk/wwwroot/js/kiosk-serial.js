// Serial card reader (Web Serial): reads card numbers from a serial port while the queue is on screen.
// A scan ends on CR or LF (CR+LF counts once) or after 200 ms without data.
// Status reported to Blazor: Connected, NotConnected, Unsupported, Ambiguous (several allowed ports and none named).
(() => {
    const RETRY_MS = 10000;
    const SILENCE_MS = 200;
    const MAX_LENGTH = 256;

    let session = null;
    let pendingStop = Promise.resolve();
    // Bumped by every start and stop: a start that waited for an earlier stop gives up when a newer call came in meanwhile
    let generation = 0;

    const isSupported = () => 'serial' in navigator;

    const report = (s, status) => {
        if (session !== s || s.stopped) return;
        s.ref.invokeMethodAsync('OnSerialStatus', status).catch(() => { });
    };

    const matches = (port, vendorId, productId) => {
        if (vendorId == null) return true;
        const info = port.getInfo();
        return info.usbVendorId === vendorId && (productId == null || info.usbProductId === productId);
    };

    const scheduleRetry = (s) => {
        clearTimeout(s.retryTimer);
        if (!s.stopped) s.retryTimer = setTimeout(() => connect(s), RETRY_MS);
    };

    async function connect(s) {
        if (s.stopped || s.port || s.connecting) return;
        let connected;
        s.connecting = new Promise(resolve => connected = resolve);
        clearTimeout(s.retryTimer);

        try {
            let ports = [];
            try {
                ports = (await navigator.serial.getPorts()).filter(port => matches(port, s.vendorId, s.productId));
            } catch {
                ports = [];
            }

            if (s.stopped) return;

            if (ports.length > 1 && s.vendorId == null) {
                report(s, 'Ambiguous');
                return;
            }

            if (ports.length === 0) {
                report(s, 'NotConnected');
                scheduleRetry(s);
                return;
            }

            const port = ports[0];
            try {
                await port.open({ baudRate: s.baudRate, dataBits: 8, stopBits: 1, parity: 'none' });
            } catch {
                report(s, 'NotConnected');
                scheduleRetry(s);
                return;
            }

            if (s.stopped) {
                try { await port.close(); } catch { }
                return;
            }

            s.port = port;
            report(s, 'Connected');
            s.readLoop = read(s, port);
        } finally {
            s.connecting = null;
            connected();
        }
    }

    async function read(s, port) {
        const decoder = new TextDecoder();
        let buffer = '';
        let silenceTimer = null;

        const flush = () => {
            clearTimeout(silenceTimer);
            const text = buffer.trim();
            buffer = '';
            if (text.length > 0 && session === s && !s.stopped) {
                s.ref.invokeMethodAsync('OnSerialData', text).catch(() => { });
            }
        };

        // A non-fatal error (e.g. framing or overrun) gives a new readable stream, a lost device leaves none
        while (port.readable && !s.stopped) {
            s.reader = port.readable.getReader();
            try {
                while (true) {
                    const { value, done } = await s.reader.read();
                    if (done) break;

                    for (const ch of decoder.decode(value, { stream: true })) {
                        if (ch === '\r' || ch === '\n') {
                            flush();
                        } else if (ch >= ' ' && buffer.length < MAX_LENGTH) {
                            // control characters (e.g. STX/ETX framing) are dropped
                            buffer += ch;
                        }
                    }

                    clearTimeout(silenceTimer);
                    if (buffer.length > 0) silenceTimer = setTimeout(flush, SILENCE_MS);
                }
            } catch {
                // read error, the outer loop continues while the port is still readable
            } finally {
                s.reader.releaseLock();
                s.reader = null;
            }
        }

        clearTimeout(silenceTimer);

        try { await port.close(); } catch { }
        if (s.port === port) s.port = null;

        if (!s.stopped) {
            report(s, 'NotConnected');
            scheduleRetry(s);
        }
    }

    async function stopSession(s) {
        s.stopped = true;
        clearTimeout(s.retryTimer);

        if (s.onConnect) navigator.serial.removeEventListener('connect', s.onConnect);

        // a port being opened is closed by connect once it sees the stop
        if (s.connecting) await s.connecting;

        if (s.reader) {
            try { await s.reader.cancel(); } catch { }
        }

        // the read loop closes the port once its reader is released
        if (s.readLoop) {
            try { await s.readLoop; } catch { }
        }
    }

    window.kioskSerialReader = {
        isSupported: () => isSupported(),

        start: async (dotNetRef, vendorId, productId, baudRate) => {
            const startGeneration = ++generation;
            const previous = session;
            session = null;
            if (previous) pendingStop = stopSession(previous);
            await pendingStop;
            if (startGeneration !== generation) return;

            const s = {
                ref: dotNetRef,
                vendorId: vendorId,
                productId: productId,
                baudRate: baudRate,
                port: null,
                reader: null,
                readLoop: null,
                retryTimer: null,
                connecting: null,
                stopped: false,
                onConnect: null
            };
            session = s;

            if (!isSupported()) {
                report(s, 'Unsupported');
                return;
            }

            // a reader plugged in later is opened at once
            s.onConnect = () => connect(s);
            navigator.serial.addEventListener('connect', s.onConnect);

            await connect(s);
        },

        stop: async () => {
            ++generation;
            const s = session;
            session = null;
            if (s) pendingStop = stopSession(s);
            await pendingStop;
        },

        // Opens the browser's port picker, returns the usb ids of the picked port (null ids for a port without them), null when cancelled, throws when the picker cannot open
        detect: async () => {
            if (!isSupported()) return null;
            try {
                const port = await navigator.serial.requestPort();
                const info = port.getInfo();
                return {
                    usbVendorId: info.usbVendorId ?? null,
                    usbProductId: info.usbProductId ?? null
                };
            } catch (e) {
                // NotFoundError = the picker was cancelled, anything else (e.g. serial blocked by policy) is reported
                if (e?.name === 'NotFoundError') return null;
                throw e;
            }
        }
    };
})();
