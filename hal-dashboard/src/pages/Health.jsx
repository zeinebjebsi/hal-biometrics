import { useEffect, useState, useCallback, useRef } from 'react';
import {
  RefreshCw, Zap, Activity, Wifi, Trash2, Play, Square,
  CheckCircle, XCircle, Clock, AlertTriangle, Server,
  Circle, RotateCcw,
} from 'lucide-react';
import { healthApi, devicesApi } from '../services/api';
import { useDeviceCache } from '../context/DeviceContext';
import { Toast, Spinner } from '../components/ui';

// ── Helpers ───────────────────────────────────────────────────────────────────

function fmtTime(v) {
  if (!v) return '—';
  const d = new Date(v);
  if (isNaN(d)) return '—';
  return d.toLocaleString('fr-FR');
}

function fmtMs(ms) {
  if (ms == null) return null;
  const n = Math.round(ms);
  if (n < 1000) return `${n}ms`;
  return `${(n / 1000).toFixed(1)}s`;
}

function responseColor(ms) {
  if (ms == null) return 'text-gray-400';
  if (ms < 100) return 'text-green-600';
  if (ms < 500) return 'text-amber-500';
  return 'text-red-500';
}

function StatusPill({ healthy, offline, size = 'md' }) {
  const cfg = healthy
    ? { bg: 'bg-green-50 text-green-700 border-green-200', dot: 'bg-green-500', label: 'Healthy' }
    : offline
    ? { bg: 'bg-red-50 text-red-700 border-red-200', dot: 'bg-red-500', label: 'Offline' }
    : { bg: 'bg-gray-100 text-gray-500 border-gray-200', dot: 'bg-gray-400', label: 'Unknown' };

  const px = size === 'lg' ? 'px-3 py-1.5 text-sm' : 'px-2.5 py-1 text-xs';
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full border font-semibold ${px} ${cfg.bg}`}>
      <span className={`w-1.5 h-1.5 rounded-full ${cfg.dot}`} />
      {cfg.label}
    </span>
  );
}

// ── Stat card ─────────────────────────────────────────────────────────────────
function StatCard({ icon: Icon, iconBg, iconColor, label, value, sub, valueClass = 'text-gray-900' }) {
  return (
    <div className="bg-white rounded-2xl border border-gray-200 shadow-sm px-5 py-4 flex items-start gap-4">
      <div className={`w-10 h-10 ${iconBg} rounded-xl flex items-center justify-center flex-shrink-0`}>
        <Icon size={18} className={iconColor} />
      </div>
      <div className="min-w-0">
        <p className="text-xs font-medium text-gray-400 uppercase tracking-wide mb-0.5">{label}</p>
        <p className={`text-xl font-bold leading-tight ${valueClass}`}>{value}</p>
        {sub && <p className="text-xs text-gray-400 mt-0.5">{sub}</p>}
      </div>
    </div>
  );
}

// ── Action button ─────────────────────────────────────────────────────────────
function ActionBtn({ icon: Icon, label, onClick, variant = 'ghost' }) {
  const base = 'flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-medium transition-colors';
  const styles = {
    ghost:   'border border-gray-200 text-gray-700 bg-white hover:bg-gray-50',
    primary: 'bg-blue-600 text-white hover:bg-blue-700',
    danger:  'bg-red-500 text-white hover:bg-red-600',
    success: 'bg-green-500 text-white hover:bg-green-600',
  };
  return (
    <button className={`${base} ${styles[variant]}`} onClick={onClick}>
      <Icon size={14} />
      {label}
    </button>
  );
}

// ── Main ──────────────────────────────────────────────────────────────────────
export default function Health() {
  const { getCached, setCached } = useDeviceCache();
  const [devices, setDevices] = useState([]);
  const [selected, setSelected] = useState('');
  const [global, setGlobal] = useState(null);
  const [deviceHealth, setDeviceHealth] = useState(null);
  const [loading, setLoading] = useState(true);
  const [toast, setToast] = useState(null);
  const [actingRow, setActingRow] = useState(null);
  const mountedRef = useRef(true);
  useEffect(() => { mountedRef.current = true; return () => { mountedRef.current = false; }; }, []);

  const notify = (m, t = 'success') => {
    setToast({ message: m, type: t });
    setTimeout(() => setToast(null), 3000);
  };

  const load = useCallback(async () => {
    // No setLoading(true) — spinner only shows on initial mount via useState(true)
    try {
      const cachedGlobal = getCached('__global__', 'health');
      if (cachedGlobal) {
        if (mountedRef.current) setGlobal(cachedGlobal);
      } else {
        const g = await healthApi.getAll();
        if (g?.success && mountedRef.current) { setGlobal(g.data); setCached('__global__', 'health', g.data); }
      }
      if (selected) {
        const cachedDevice = getCached(selected, 'health');
        if (cachedDevice) {
          if (mountedRef.current) setDeviceHealth(cachedDevice);
        } else {
          const d = await healthApi.getDevice(selected);
          if (d?.success && mountedRef.current) { setDeviceHealth(d.data); setCached(selected, 'health', d.data); }
        }
      }
    } catch (e) { console.error(e); }
    finally { if (mountedRef.current) setLoading(false); }
  }, [selected, getCached, setCached]);

  // Load devices only once on mount
  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (!mountedRef.current) return;
      if (r?.success) {
        setDevices(r.data || []);
        setSelected(s => s || r.data?.[0]?.deviceId || r.data?.[0]?.DeviceId || '');
      }
    });
  }, []);

  useEffect(() => { load(); }, [load]);

  async function act(fn, msg) {
    try {
      const r = selected ? await fn(selected) : await fn();
      if (r?.success !== false) { notify(msg); load(); }
      else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  async function actRow(id, fn, msg) {
    setActingRow(id);
    try {
      const r = await fn(id);
      if (r?.success !== false) notify(msg);
      else notify(r?.message || 'Failed', 'error');
      load();
    } catch { notify('Error', 'error'); }
    finally { setActingRow(null); }
  }

  if (loading && !global) return <div className="flex justify-center py-20"><Spinner /></div>;

  const status = deviceHealth?.status || global?.status || 'Unknown';
  const isHealthy = ['healthy', 'online'].includes(String(status).toLowerCase());
  const responseTime = deviceHealth?.responseTimeMs ?? null;
  const allDevices = Array.isArray(devices) ? devices : [];
  const healthyCount = allDevices.filter(d => {
    const s = String(d.status ?? d.Status ?? d.connectionStatus ?? '').toLowerCase();
    return s === 'healthy' || s === 'online' || s === 'connected' || d.isConnected === true;
  }).length;

  return (
    <div className="space-y-6">

      {/* ── Header ──────────────────────────────────────────────────────────── */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-gray-900">Health</h1>
          <p className="text-sm text-gray-500">System and device health monitoring</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <select
            value={selected}
            onChange={e => setSelected(e.target.value)}
            className="px-3 py-2 border border-gray-200 rounded-xl text-sm focus:outline-none focus:ring-2 focus:ring-blue-400 bg-white text-gray-700">
            <option value="">All Devices</option>
            {devices.map(d => {
              const id = d.deviceId || d.DeviceId;
              return <option key={id} value={id}>{id}</option>;
            })}
          </select>
          <ActionBtn icon={RefreshCw} label="Refresh" onClick={load} />
          <ActionBtn icon={Play}  label="Start" onClick={() => act(healthApi.startMonitor, 'Monitoring started')} variant="primary" />
          <ActionBtn icon={Square} label="Stop"  onClick={() => act(healthApi.stopMonitor, 'Monitoring stopped')} variant="danger" />
        </div>
      </div>

      {/* ── Stat cards ──────────────────────────────────────────────────────── */}
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
        <StatCard
          icon={isHealthy ? CheckCircle : XCircle}
          iconBg={isHealthy ? 'bg-green-50' : 'bg-red-50'}
          iconColor={isHealthy ? 'text-green-500' : 'text-red-500'}
          label="Status"
          value={isHealthy ? 'Healthy' : 'Unhealthy'}
          valueClass={isHealthy ? 'text-green-600' : 'text-red-600'}
          sub={selected || 'All devices'}
        />
        <StatCard
          icon={Activity}
          iconBg="bg-blue-50"
          iconColor={responseTime != null ? responseColor(responseTime).replace('text-', 'text-') : 'text-gray-400'}
          label="Response Time"
          value={fmtMs(responseTime) ?? '—'}
          valueClass={responseTime != null ? responseColor(responseTime) : 'text-gray-400'}
          sub={responseTime != null ? (responseTime < 100 ? 'Excellent' : responseTime < 500 ? 'Good' : 'Slow') : 'No data'}
        />
        <StatCard
          icon={Server}
          iconBg="bg-violet-50"
          iconColor="text-violet-500"
          label="Devices"
          value={`${healthyCount} / ${allDevices.length}`}
          sub={`${allDevices.length - healthyCount} issue${allDevices.length - healthyCount !== 1 ? 's' : ''}`}
        />
        <StatCard
          icon={Clock}
          iconBg="bg-amber-50"
          iconColor="text-amber-500"
          label="Last Check"
          value={deviceHealth?.lastChecked ? new Date(deviceHealth.lastChecked).toLocaleTimeString('fr-FR') : '—'}
          sub={deviceHealth?.lastChecked ? new Date(deviceHealth.lastChecked).toLocaleDateString('fr-FR') : 'Never'}
        />
      </div>

      {/* ── Middle row ──────────────────────────────────────────────────────── */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-5">

        {/* Quick actions */}
        <div className="bg-white rounded-2xl border border-gray-200 shadow-sm p-5">
          <div className="flex items-center gap-2 mb-4">
            <div className="w-7 h-7 bg-blue-50 rounded-lg flex items-center justify-center">
              <Zap size={14} className="text-blue-500" />
            </div>
            <h3 className="font-semibold text-gray-800 text-sm">Quick Actions</h3>
          </div>
          <div className="grid grid-cols-2 gap-2">
            <button
              onClick={() => act(healthApi.check, 'Health check completed')}
              className="flex items-center gap-2 px-4 py-3 bg-blue-600 text-white rounded-xl text-sm font-medium hover:bg-blue-700 transition-colors">
              <Zap size={14} /> Run Check
            </button>
            <button
              onClick={() => act(healthApi.ping, 'Ping sent')}
              className="flex items-center gap-2 px-4 py-3 border border-gray-200 text-gray-700 bg-white rounded-xl text-sm font-medium hover:bg-gray-50 transition-colors">
              <Activity size={14} /> Ping Device
            </button>
            <button
              onClick={() => act(healthApi.startMonitor, 'Reconnect requested')}
              className="flex items-center gap-2 px-4 py-3 border border-gray-200 text-gray-700 bg-white rounded-xl text-sm font-medium hover:bg-gray-50 transition-colors">
              <Wifi size={14} /> Reconnect All
            </button>
            <button
              onClick={() => notify('Cache cleared')}
              className="flex items-center gap-2 px-4 py-3 border border-gray-200 text-gray-700 bg-white rounded-xl text-sm font-medium hover:bg-gray-50 transition-colors">
              <Trash2 size={14} /> Clear Cache
            </button>
          </div>
        </div>

        {/* Device health details */}
        <div className="bg-white rounded-2xl border border-gray-200 shadow-sm p-5">
          <div className="flex items-center gap-2 mb-4">
            <div className="w-7 h-7 bg-violet-50 rounded-lg flex items-center justify-center">
              <Server size={14} className="text-violet-500" />
            </div>
            <h3 className="font-semibold text-gray-800 text-sm">Device Details</h3>
          </div>
          <div className="space-y-0 divide-y divide-gray-100">
            {[
              { label: 'Device', value: <span className="font-mono text-xs text-gray-700">{selected || 'Global'}</span> },
              { label: 'Status', value: <StatusPill healthy={isHealthy} offline={!isHealthy} /> },
              { label: 'Last Check', value: <span className="text-xs text-gray-700">{deviceHealth?.lastChecked ? fmtTime(deviceHealth.lastChecked) : '—'}</span> },
              { label: 'Last Success', value: <span className="text-xs text-gray-700">{fmtTime(deviceHealth?.lastSuccessfulOperation)}</span> },
              {
                label: 'Response',
                value: responseTime != null
                  ? <span className={`text-sm font-semibold ${responseColor(responseTime)}`}>{fmtMs(responseTime)}</span>
                  : <span className="text-xs text-gray-400">—</span>
              },
            ].map(({ label, value }) => (
              <div key={label} className="flex items-center justify-between py-2.5">
                <span className="text-xs text-gray-400 font-medium">{label}</span>
                <span>{value}</span>
              </div>
            ))}
          </div>
        </div>
      </div>

      {/* ── All devices table ────────────────────────────────────────────────── */}
      <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
        <div className="px-6 py-4 border-b border-gray-100 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <div className="w-7 h-7 bg-gray-50 rounded-lg flex items-center justify-center">
              <Server size={14} className="text-gray-400" />
            </div>
            <div>
              <h3 className="font-semibold text-gray-800 text-sm">All Devices</h3>
              <p className="text-xs text-gray-400">{healthyCount} healthy · {allDevices.length - healthyCount} with issues</p>
            </div>
          </div>
          <span className="flex items-center gap-1.5 text-xs text-gray-400">
            <Circle size={7} fill="currentColor" className={healthyCount === allDevices.length && allDevices.length > 0 ? 'text-green-500' : 'text-amber-400'} />
            {healthyCount === allDevices.length && allDevices.length > 0 ? 'All systems go' : 'Attention needed'}
          </span>
        </div>

        <table className="w-full text-sm">
          <thead>
            <tr className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide border-b border-gray-100">
              <th className="px-5 py-3.5 text-left">Device</th>
              <th className="px-5 py-3.5 text-left">Status</th>
              <th className="px-5 py-3.5 text-left">Response</th>
              <th className="px-5 py-3.5 text-left">Last Check</th>
              <th className="px-5 py-3.5 text-left">Error</th>
              <th className="px-5 py-3.5 text-right">Actions</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {allDevices.length === 0 ? (
              <tr>
                <td colSpan={6} className="px-5 py-16 text-center">
                  <div className="w-12 h-12 bg-gray-100 rounded-xl flex items-center justify-center mx-auto mb-3">
                    <Server size={20} className="text-gray-300" />
                  </div>
                  <p className="text-sm text-gray-500 font-medium">No devices found</p>
                  <p className="text-xs text-gray-400 mt-0.5">Connect a device to start monitoring</p>
                </td>
              </tr>
            ) : allDevices.map(device => {
              const id = device.deviceId || device.DeviceId;
              const isCurrent = id === selected;
              const h = isCurrent ? (deviceHealth || {}) : device;
              const statusRaw = String(
                h.status ?? h.Status ?? h.connectionStatus ?? h.ConnectionStatus ?? ''
              ).toLowerCase();
              const rowHealthy = isCurrent
                ? isHealthy
                : (statusRaw === 'healthy' || statusRaw === 'online' || statusRaw === 'connected' ||
                   h.isConnected === true || h.IsConnected === true);
              const rowOffline = !rowHealthy && (
                statusRaw === 'offline' || statusRaw === 'disconnected' ||
                h.isConnected === false || h.IsConnected === false
              );
              const rt = h.responseTimeMs ?? h.ResponseTimeMs ?? h.responseTime ?? h.ResponseTime;
              const errCode = h.errorCode ?? h.ErrorCode;
              const lastChk = h.lastCheck ?? h.LastCheck;
              const isActing = actingRow === id;

              return (
                <tr
                  key={id}
                  className={`transition-colors hover:bg-gray-50/80 ${isCurrent ? 'bg-blue-50/30' : ''}`}>
                  <td className="px-5 py-4">
                    <div className="flex items-center gap-2.5">
                      <div className={`w-2 h-2 rounded-full flex-shrink-0 ${rowHealthy ? 'bg-green-400' : rowOffline ? 'bg-red-400' : 'bg-gray-300'}`} />
                      <div>
                        <span className="font-mono text-xs text-gray-800 font-medium">{id}</span>
                        {isCurrent && (
                          <span className="ml-2 px-1.5 py-0.5 bg-blue-100 text-blue-600 text-[10px] rounded font-medium">selected</span>
                        )}
                      </div>
                    </div>
                  </td>
                  <td className="px-5 py-4">
                    <StatusPill healthy={rowHealthy} offline={rowOffline} />
                  </td>
                  <td className="px-5 py-4">
                    {rt != null
                      ? <span className={`text-sm font-semibold ${responseColor(rt)}`}>{fmtMs(rt)}</span>
                      : <span className="text-gray-300 text-xs">—</span>}
                  </td>
                  <td className="px-5 py-4 text-xs text-gray-500 tabular-nums">
                    {lastChk ? new Date(lastChk).toLocaleTimeString('fr-FR') : '—'}
                  </td>
                  <td className="px-5 py-4">
                    {errCode
                      ? <span className="inline-flex items-center gap-1 px-2 py-0.5 bg-red-50 border border-red-100 text-red-600 rounded text-xs font-mono">
                          <AlertTriangle size={10} /> {errCode}
                        </span>
                      : <span className="text-gray-300 text-xs">—</span>}
                  </td>
                  <td className="px-5 py-4 text-right">
                    <button
                      onClick={() => actRow(id, healthApi.check, `Check complete for ${id}`)}
                      disabled={isActing}
                      className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-gray-600 bg-gray-100 rounded-lg hover:bg-gray-200 disabled:opacity-50 transition-colors">
                      {isActing
                        ? <RefreshCw size={11} className="animate-spin" />
                        : <RotateCcw size={11} />}
                      {isActing ? 'Checking…' : 'Check'}
                    </button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {toast && <Toast message={toast.message} type={toast.type} onClose={() => setToast(null)} />}
    </div>
  );
}
