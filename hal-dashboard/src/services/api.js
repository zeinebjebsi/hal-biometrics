const BASE = 'http://localhost:8080/api';

// Per-device serial queue — ZKTeco only accepts 1 TCP connection at a time.
// Wrapping calls in this queue ensures they execute one after another per device.
const _deviceQueues = {};
const _queueLastUsedAt = {};
const ZK_VENDOR = 'zkteco';

function sleep(ms) {
  return new Promise(resolve => setTimeout(resolve, ms));
}

function getVendorFromDeviceId(deviceId = '') {
  return String(deviceId).split('_')[0]?.toLowerCase() || '';
}

function isZktecoDevice(deviceId = '') {
  return getVendorFromDeviceId(deviceId) === ZK_VENDOR;
}

function shouldAutoReconnect(response) {
  if (!response || response.success !== false) return false;
  const msg = String(response.message || '').toLowerCase();
  const code = String(response.errorCode || '').toLowerCase();
  return (
    code === 'connect_timeout' ||
    code === 'network_unreachable' ||
    msg.includes('device not found') ||
    msg.includes('not connected') ||
    msg.includes('disconnected') ||
    msg.includes('bridge unavailable')
  );
}

function parseDeviceId(deviceId = '') {
  const parts = String(deviceId).split('_');
  if (parts.length < 3) return null;
  const vendorName = parts[0];
  const ipAddress = parts[1];
  const port = Number(parts[2]);
  if (!vendorName || !ipAddress || Number.isNaN(port)) return null;
  return { vendorName, ipAddress, port };
}

export function queuedDeviceRequest(deviceId, apiFn) {
  // Keep true parallelism for non-ZKTeco devices and generic APIs.
  if (!deviceId || !isZktecoDevice(deviceId)) {
    return Promise.resolve().then(apiFn);
  }

  if (!_deviceQueues[deviceId]) _deviceQueues[deviceId] = Promise.resolve();
  _queueLastUsedAt[deviceId] = Date.now();
  const next = _deviceQueues[deviceId].then(() => apiFn(), () => apiFn());
  _deviceQueues[deviceId] = next.catch(() => {});

  // Opportunistic cleanup to avoid unbounded map growth during long sessions.
  for (const key of Object.keys(_queueLastUsedAt)) {
    if (Date.now() - _queueLastUsedAt[key] > 10 * 60 * 1000) {
      delete _queueLastUsedAt[key];
      delete _deviceQueues[key];
    }
  }
  return next;
}

export async function stableDeviceRequest(deviceId, apiFn, options = {}) {
  const { autoReconnect = true, reconnectDelayMs = 3000, busyRetries = 6 } = options;
  const run = () => queuedDeviceRequest(deviceId, apiFn);
  let first = await run();

  // If backend is temporarily busy on same device, retry a few times with short backoff.
  for (let i = 0; i < busyRetries; i++) {
    if (String(first?.errorCode || '').toLowerCase() !== 'device_busy') break;
    await sleep(1000 * (i + 1));
    first = await run();
  }

  // Auto reconnect only for ZKTeco transport-level failures.
  if (!autoReconnect || !isZktecoDevice(deviceId) || !shouldAutoReconnect(first)) {
    return first;
  }

  // Let backend auto-heal/reconnect; avoid forcing /connect from frontend because
  // reconnect payload may miss vendor-specific options and destabilize multi-device sessions.
  await sleep(reconnectDelayMs);

  return run();
}

// Timeouts
// ZKTeco bridge operations (users/logs) can take > 60s depending on device state/reconnect.
const DEVICE_TIMEOUT = 300000; // 300 seconds for device operations
const DEFAULT_TIMEOUT = 60000; // 60 seconds default

/**
 * Core request function with timeout and external abort support
 * @param {string} method - HTTP method
 * @param {string} url - API endpoint
 * @param {object} body - Request body (optional)
 * @param {number} timeoutMs - Timeout in milliseconds
 * @param {AbortSignal} externalSignal - External abort signal for cancellation
 */
async function req(method, url, body, timeoutMs = DEFAULT_TIMEOUT, externalSignal = null) {
  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), timeoutMs);

  // If external signal provided, abort when it aborts
  const abortHandler = () => controller.abort();
  if (externalSignal) {
    if (externalSignal.aborted) {
      clearTimeout(timeoutId);
      return { success: false, data: null, message: 'Request cancelled', aborted: true };
    }
    externalSignal.addEventListener('abort', abortHandler);
  }

  try {
    const token = localStorage.getItem('hal_token');
    const opts = {
      method,
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
      signal: controller.signal,
    };
    if (body !== undefined) opts.body = JSON.stringify(body);
    
    const res = await fetch(BASE + url, opts);
    clearTimeout(timeoutId);
    if (externalSignal) externalSignal.removeEventListener('abort', abortHandler);

    // Token expired or invalid — clear storage and redirect to login
    if (res.status === 401) {
      localStorage.removeItem('hal_token');
      localStorage.removeItem('hal_user');
      if (!window.location.pathname.includes('/login')) {
        window.location.href = '/login';
      }
      return { success: false, data: null, message: 'Session expired. Please log in again.', status: 401 };
    }

    try {
      const json = await res.json();
      // NORMALIZE RESPONSE: Handle both PascalCase (C#) and camelCase
      const success = json.success === true || json.Success === true;
      const data = json.data ?? json.Data ?? null;
      const message = json.message || json.Message || json.errorMessage || json.ErrorMessage || null;
      const errorCode = json.errorCode || json.ErrorCode || null;
      
      // If we have data and res.ok, consider it successful even without explicit success flag
      const hasData = data !== null && data !== undefined;
      return {
        success: success || (res.ok && hasData),
        data,
        message,
        errorCode,
        status: res.status
      };
    } catch { 
      return { success: res.ok, data: null, message: null, errorCode: null, status: res.status }; 
    }
  } catch (error) {
    clearTimeout(timeoutId);
    if (externalSignal) externalSignal.removeEventListener('abort', abortHandler);
    
    if (error.name === 'AbortError') {
      if (externalSignal?.aborted) {
        return { success: false, data: null, message: 'Request cancelled', aborted: true };
      }
      return { success: false, data: null, message: 'Request timeout', timeout: true };
    }
    return { success: false, data: null, message: error.message };
  }
}

// Helper functions with optional signal parameter
const get  = (url, timeout, signal)       => req('GET',    url, undefined, timeout, signal);
const post = (url, body, timeout, signal) => req('POST',   url, body, timeout, signal);
const put  = (url, body, timeout, signal) => req('PUT',    url, body, timeout, signal);
const del  = (url, timeout, signal)       => req('DELETE', url, undefined, timeout, signal);

async function postWithFallback(primaryUrl, fallbackUrl, body = null, timeout = DEFAULT_TIMEOUT) {
  const first = await post(primaryUrl, body, timeout);
  const message = String(first?.message || '').toLowerCase();
  const isNotFound = first?.success === false && (
    first?.status === 404 ||
    message.includes('404') ||
    message.includes('not found')
  );
  if (!isNotFound || !fallbackUrl) return first;
  return post(fallbackUrl, body, timeout);
}

function isHikvisionDevice(deviceId = '') {
  return String(deviceId).toLowerCase().startsWith('hikvision_');
}

async function postByVendorPath(deviceId, action, timeout = DEFAULT_TIMEOUT) {
  const v1 = `/devices/${deviceId}/${action}`;
  const v2 = `/v2/devices/${deviceId}/${action}`;
  // Hikvision devices are usually connected via v2 registry.
  if (isHikvisionDevice(deviceId)) {
    return postWithFallback(v2, v1, null, timeout);
  }
  // ZKTeco and legacy adapters use v1 controller paths.
  return postWithFallback(v1, v2, null, timeout);
}

// ── Devices ──────────────────────────────────────────────────────────────────
export const devicesApi = {
  getAll:         (signal)     => get('/devices', DEFAULT_TIMEOUT, signal),
  getOne:         (id, signal) => get(`/devices/${id}`, DEFAULT_TIMEOUT, signal),
  getVendors:     (signal)     => get('/devices/vendors', DEFAULT_TIMEOUT, signal),
  // Use v2 connect endpoint (same one validated via Postman).
  connect:        (data)       => post('/v2/devices/connect', data, DEVICE_TIMEOUT),
  disconnect:     (id)         => post(`/devices/${id}/disconnect`, null, DEFAULT_TIMEOUT),
  disconnectAll:  ()           => post('/devices/disconnect-all', null, DEFAULT_TIMEOUT),
  syncTime:       (id)         => postByVendorPath(id, 'sync-time', DEFAULT_TIMEOUT),
  reboot:         (id)         => postByVendorPath(id, 'reboot', DEFAULT_TIMEOUT),
  getInfo:        (id, signal) => get(`/v2/devices/${id}/info`, DEVICE_TIMEOUT, signal),
};

// ── Users ─────────────────────────────────────────────────────────────────────
export const usersApi = {
  getAll:   (deviceId, signal)       => get(`/devices/${deviceId}/users`, DEVICE_TIMEOUT, signal),
  getOne:   (deviceId, userId)       => get(`/devices/${deviceId}/users/${userId}`, DEFAULT_TIMEOUT),
  getCount: (deviceId, signal)       => get(`/devices/${deviceId}/users/count`, DEFAULT_TIMEOUT, signal),
  add:      (deviceId, data)         => post(`/devices/${deviceId}/users`, data, DEVICE_TIMEOUT),
  update:   (deviceId, userId, data) => put(`/devices/${deviceId}/users/${userId}`, data, DEFAULT_TIMEOUT),
  remove:   (deviceId, userId)       => del(`/devices/${deviceId}/users/${userId}`, DEFAULT_TIMEOUT),
  removeAll:(deviceId)               => del(`/devices/${deviceId}/users`, DEVICE_TIMEOUT),
};

// ── Attendance ────────────────────────────────────────────────────────────────
export const attendanceApi = {
  getAll:   (deviceId, signal) => get(`/devices/${deviceId}/attendance`, DEVICE_TIMEOUT, signal),
  getToday: (deviceId, signal) => get(`/devices/${deviceId}/attendance/today`, DEVICE_TIMEOUT, signal),
  getCount: (deviceId, signal) => get(`/devices/${deviceId}/attendance/count`, DEFAULT_TIMEOUT, signal),
  clear:    (deviceId)         => del(`/devices/${deviceId}/attendance`, DEVICE_TIMEOUT),
};

// ── Doors ─────────────────────────────────────────────────────────────────────
export const doorsApi = {
  getAll:   (deviceId, signal) => get(`/devices/${deviceId}/doors`, DEFAULT_TIMEOUT, signal),
  getOne:   (deviceId, doorId) => get(`/devices/${deviceId}/doors/${doorId}`, DEFAULT_TIMEOUT),
  open:     (deviceId, doorId) => post(`/devices/${deviceId}/doors/${doorId}/open`, null, DEFAULT_TIMEOUT),
  lock:     (deviceId, doorId) => post(`/devices/${deviceId}/doors/${doorId}/lock`, null, DEFAULT_TIMEOUT),
  unlock:   (deviceId, doorId) => post(`/devices/${deviceId}/doors/${doorId}/unlock`, null, DEFAULT_TIMEOUT),
  openAll:  (deviceId)         => post(`/devices/${deviceId}/doors/open-all`, null, DEFAULT_TIMEOUT),
  lockAll:  (deviceId)         => post(`/devices/${deviceId}/doors/lock-all`, null, DEFAULT_TIMEOUT),
};

// ── Events ────────────────────────────────────────────────────────────────────
export const eventsApi = {
  start:     (deviceId)        => post(`/devices/${deviceId}/events/start`, null, DEFAULT_TIMEOUT),
  stop:      (deviceId)        => post(`/devices/${deviceId}/events/stop`, null, DEFAULT_TIMEOUT),
  getStatus: (deviceId)        => get(`/devices/${deviceId}/events/status`, DEFAULT_TIMEOUT),
};

// ── Health ────────────────────────────────────────────────────────────────────
export const healthApi = {
  getAll:         (signal)     => get('/health', DEFAULT_TIMEOUT, signal),
  getDevice:      (id)         => get(`/health/${id}`, DEFAULT_TIMEOUT),
  check:          (id)         => post(`/health/${id}/check`, null, DEFAULT_TIMEOUT),
  ping:           (id)         => post(`/health/${id}/ping`, null, DEFAULT_TIMEOUT),
  startMonitor:   ()           => post('/health/start', null, DEFAULT_TIMEOUT),
  stopMonitor:    ()           => post('/health/stop', null, DEFAULT_TIMEOUT),
  setInterval:    (sec)        => post(`/health/interval/${sec}`, null, DEFAULT_TIMEOUT),
  setThresholds:  (data)       => post('/health/thresholds', data, DEFAULT_TIMEOUT),
};

// ── Audit ─────────────────────────────────────────────────────────────────────
export const auditApi = {
  query:      (data, signal)   => post('/audit/query', data, DEFAULT_TIMEOUT, signal),
  byDevice:   (deviceId)       => get(`/audit/device/${deviceId}`, DEFAULT_TIMEOUT),
  byUser:     (userId)         => get(`/audit/user/${userId}`, DEFAULT_TIMEOUT),
  count:      (data)           => post('/audit/count', data, DEFAULT_TIMEOUT),
  export:     (data)           => post('/audit/export', data, DEFAULT_TIMEOUT),
  purge:      ()               => del('/audit/purge', DEFAULT_TIMEOUT),
};

// ── Backup ────────────────────────────────────────────────────────────────────
export const backupApi = {
  create:      (data)           => post('/backup/create', data, DEVICE_TIMEOUT),
  restore:     (data)           => post('/backup/restore', data, DEVICE_TIMEOUT),
  getAll:      ()               => get('/backup', DEFAULT_TIMEOUT),
  byDevice:    (deviceId)       => get(`/backup/device/${deviceId}`, DEFAULT_TIMEOUT),
  getOne:      (id)             => get(`/backup/${id}`, DEFAULT_TIMEOUT),
  remove:      (id)             => del(`/backup/${id}`, DEFAULT_TIMEOUT),
  verify:      (id)             => post(`/backup/${id}/verify`, null, DEFAULT_TIMEOUT),
  downloadUrl: (id)             => `${BASE}/backup/download/${id}`,
};

// ── Cache (fast fallback) ─────────────────────────────────────────────────────
export const cacheApi = {
  getUsers: (deviceId, signal) => get(`/cache/${deviceId}/users`, DEFAULT_TIMEOUT, signal),
  getLogs:  (deviceId, signal) => get(`/cache/${deviceId}/logs`, DEFAULT_TIMEOUT, signal),
};

// ── Legacy compat ─────────────────────────────────────────────────────────────
export const apiService = {
  getDevices:      (signal) => devicesApi.getAll(signal),
  getVendors:      ()       => devicesApi.getVendors(),
  connectDevice:   (d)      => devicesApi.connect(d),
  disconnectDevice:(id)     => devicesApi.disconnect(id),
  getDeviceInfo:   (id, signal) => devicesApi.getInfo(id, signal),
};
