import { useEffect, useState, useCallback, useMemo, useRef } from 'react';
import { FileText, Trash2, Download, RefreshCw } from 'lucide-react';
import { auditApi, devicesApi, usersApi } from '../services/api';
import { useDeviceCache } from '../context/DeviceContext';
import { PageHeader, Btn, Card, Input, Select, Toast, Spinner } from '../components/ui';
import { jsPDF } from 'jspdf';
import autoTable from 'jspdf-autotable';

const CATEGORIES = ['All', 'Access', 'System', 'Errors'];
const categoryFilters = {
  Access: ['CheckIn', 'CheckOut', 'AccessDenied', 'AccessGranted'],
  System: ['DeviceConnected', 'DeviceDisconnected', 'DeviceTimeout', 'DeviceRebooted', 'Connect', 'Disconnect', 'AddUser', 'DeleteUser', 'UpdateUser', 'BackupCreated', 'LogsCleared', 'UserAdd', 'UserDelete', 'UserUpdate'],
  Errors: ['Error', 'CONNECT_TIMEOUT', 'DEVICE_BUSY', 'AccessDenied']
};

function ActionBadge({ action }) {
  const styles = {
    CheckIn: { bg: 'bg-green-100', text: 'text-green-700', icon: '✅' },
    CheckOut: { bg: 'bg-blue-100', text: 'text-blue-700', icon: '🚪' },
    AccessDenied: { bg: 'bg-red-100', text: 'text-red-700', icon: '❌' },
    DeviceConnected: { bg: 'bg-green-100', text: 'text-green-700', icon: '🔌' },
    DeviceDisconnected: { bg: 'bg-gray-100', text: 'text-gray-600', icon: '🔌' },
    AddUser: { bg: 'bg-purple-100', text: 'text-purple-700', icon: '👤' },
    DeleteUser: { bg: 'bg-red-100', text: 'text-red-700', icon: '🗑️' },
    BackupCreated: { bg: 'bg-blue-100', text: 'text-blue-700', icon: '💾' },
    Error: { bg: 'bg-red-100', text: 'text-red-700', icon: '⚠️' },
    Connect: { bg: 'bg-green-100', text: 'text-green-700', icon: '🔌' },
    Disconnect: { bg: 'bg-gray-100', text: 'text-gray-600', icon: '🔌' },
    UserAdd: { bg: 'bg-purple-100', text: 'text-purple-700', icon: '👤' },
    UserDelete: { bg: 'bg-red-100', text: 'text-red-700', icon: '🗑️' }
  };
  const style = styles[action] || { bg: 'bg-gray-100', text: 'text-gray-600', icon: '📋' };
  return (
    <span className={`inline-flex items-center gap-1 px-2 py-1 rounded-full text-xs font-medium ${style.bg} ${style.text}`}>
      {style.icon} {action || 'Unknown'}
    </span>
  );
}

function VerifyModeIcon({ mode }) {
  const modes = {
    Fingerprint: { icon: '👆', label: 'Fingerprint' },
    Card: { icon: '💳', label: 'Card' },
    Password: { icon: '🔐', label: 'Password' },
    Face: { icon: '😊', label: 'Face' }
  };
  const found = Object.entries(modes).find(([key]) =>
    String(mode || '').toLowerCase().includes(key.toLowerCase())
  );
  const { icon, label } = found?.[1] || { icon: '📋', label: mode || 'Unknown' };
  return (
    <span className="flex items-center gap-1.5 text-sm text-gray-600">
      <span>{icon}</span>
      <span>{label}</span>
    </span>
  );
}

export default function Audit() {
  const { getCached, setCached } = useDeviceCache();
  const [devices, setDevices] = useState([]);
  const [logs, setLogs] = useState([]);
  const [usersMapByDevice, setUsersMapByDevice] = useState({});
  const [loading, setLoading] = useState(true);
  const [filterDevice, setFilterDevice] = useState('');
  const [filterUser, setFilterUser] = useState('');
  const [filterDate, setFilterDate] = useState('');
  const [activeCategory, setActiveCategory] = useState('All');
  const [lastRefresh, setLastRefresh] = useState(null);
  const [toast, setToast] = useState(null);
  const mountedRef = useRef(true);
  useEffect(() => { mountedRef.current = true; return () => { mountedRef.current = false; }; }, []);

  const notify = (m, t = 'success') => { setToast({ message: m, type: t }); setTimeout(() => setToast(null), 3000); };

  const load = useCallback(async () => {
    // No setLoading(true) here — prevents full-page spinner on every filter change / poll
    try {
      const cacheKey = `${filterDevice || 'all'}|${filterUser || 'all'}|${filterDate || 'all'}`;
      const cachedLogs = getCached(cacheKey, 'audit');
      if (Array.isArray(cachedLogs)) {
        if (!mountedRef.current) return;
        setLogs(cachedLogs);
        setLastRefresh(new Date());
        setLoading(false);
        return;
      }
      const r = await auditApi.query({ deviceId: filterDevice || undefined, userId: filterUser || undefined, date: filterDate || undefined });
      if (!mountedRef.current) return;
      if (r?.success) {
        const nextLogs = r.data || [];
        setLogs(nextLogs);
        setCached(cacheKey, 'audit', nextLogs);
        setLastRefresh(new Date());
      }
    } catch (e) { console.error(e); }
    finally { if (mountedRef.current) setLoading(false); }
  }, [filterDevice, filterUser, filterDate, getCached, setCached]);

  useEffect(() => {
    devicesApi.getAll().then(r => { if (mountedRef.current && r?.success) setDevices(r.data || []); });
  }, []);

  useEffect(() => {
    load();
    const interval = setInterval(load, 30000);
    return () => clearInterval(interval);
  }, [load]);

  useEffect(() => {
    function buildUserMap(users) {
      const map = {};
      users.forEach(u => {
        const id = String(u.id || u.Id || u.userId || u.UserId);
        map[id] = u.name || u.Name || `User ${id}`;
      });
      return map;
    }

    const ids = new Set();
    if (filterDevice) ids.add(filterDevice);
    logs.forEach(l => {
      const id = l.deviceId || l.DeviceId;
      if (id) ids.add(id);
    });

    ids.forEach(deviceId => {
      const cached = getCached(deviceId, 'users');
      if (Array.isArray(cached) && cached.length > 0) {
        const map = buildUserMap(cached);
        setUsersMapByDevice(prev => ({ ...prev, [deviceId]: map }));
        return;
      }

      usersApi.getAll(deviceId)
        .then(res => {
          if (!Array.isArray(res?.data) || res.data.length === 0) return;
          const map = buildUserMap(res.data);
          setUsersMapByDevice(prev => ({ ...prev, [deviceId]: map }));
        })
        .catch(() => {});
    });
  }, [filterDevice, logs, getCached]);

  const filteredLogs = useMemo(() => {
    if (activeCategory === 'All') return logs;
    const allowed = categoryFilters[activeCategory] || [];
    return logs.filter(log => {
      const action = log.action || log.Action || '';
      if (allowed.includes(action)) return true;
      if (activeCategory === 'Errors') {
        return action.includes('Error') || action.includes('Denied') || action.includes('Timeout');
      }
      return false;
    });
  }, [logs, activeCategory]);

  const displayedLogs = filteredLogs;

  function formatTimestamp(log) {
    const raw = log.timestamp || log.Timestamp || log.time;
    if (!raw) return '—';
    const d = new Date(raw);
    if (Number.isNaN(d.getTime())) return String(raw);
    return d.toLocaleString('fr-FR', {
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit'
    });
  }

  function resolveUserName(deviceId, userId) {
    if (!userId) return 'System';
    const perDevice = usersMapByDevice[deviceId] || {};
    return perDevice[String(userId)] || `User ${userId}`;
  }

  function shortDeviceId(deviceId) {
    if (!deviceId) return '—';
    const parts = String(deviceId).split('_');
    if (parts.length === 3) {
      const vendor = parts[0];
      const ipTail = parts[1].split('.').pop();
      const port = parts[2];
      return (
        <div>
          <p className="text-sm font-medium text-gray-800">{vendor} · {ipTail}</p>
          <p className="text-xs text-gray-400">Port: {port}</p>
        </div>
      );
    }
    return <span className="text-sm text-gray-800">{deviceId}</span>;
  }

  function getRelativeTime(timestamp) {
    const t = new Date(timestamp).getTime();
    if (Number.isNaN(t)) return 'Unknown time';
    const diff = Date.now() - t;
    const minutes = Math.floor(diff / 60000);
    const hours = Math.floor(diff / 3600000);
    const days = Math.floor(diff / 86400000);
    if (minutes < 1) return 'Just now';
    if (minutes < 60) return `${minutes} min ago`;
    if (hours < 24) return `${hours}h ago`;
    return `${days} days ago`;
  }

  function handleResetFilters() {
    setFilterDevice('');
    setFilterUser('');
    setFilterDate('');
    setActiveCategory('All');
  }

  function exportLogs() {
    try {
      const doc = new jsPDF({ orientation: 'landscape', unit: 'pt', format: 'a4' });
      const generatedAt = new Date().toLocaleString();
      const title = `Audit Logs - ${filterDevice || 'All Devices'}`;

      const rows = filteredLogs.map(l => ([
        l.timestamp || l.Timestamp || l.time || '—',
        l.deviceId || l.DeviceId || '—',
        l.userId || l.UserId || '—',
        l.action || l.Action || '—',
        l.details || l.Details || l.description || '—'
      ]));

      doc.setFontSize(14);
      doc.text(title, 40, 36);
      doc.setFontSize(10);
      doc.text(`Generated: ${generatedAt}`, 40, 54);
      doc.text(`Rows: ${rows.length}`, 40, 70);

      autoTable(doc, {
        head: [['Time', 'Device', 'User', 'Action', 'Details']],
        body: rows,
        startY: 84,
        styles: { fontSize: 9, cellPadding: 4 },
        headStyles: { fillColor: [41, 128, 185] }
      });

      doc.save(`audit-${new Date().toISOString().split('T')[0]}.pdf`);
      notify('PDF exported');
    } catch {
      notify('Export failed', 'error');
    }
  }

  async function purge() {
    if (!confirm('Purge ALL audit logs?')) return;
    try {
      const r = await auditApi.purge();
      if (r?.success) { notify('Logs purged'); load(); }
      else notify('Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  const stats = [
    { label: 'Total', value: filteredLogs.length, color: 'text-gray-800' },
    {
      label: 'Check-ins',
      value: filteredLogs.filter(l => (l.action || l.Action) === 'CheckIn').length,
      color: 'text-green-600'
    },
    {
      label: 'Errors',
      value: filteredLogs.filter(l => {
        const action = l.action || l.Action || '';
        return action.includes('Error') || action.includes('Denied') || action.includes('Timeout');
      }).length,
      color: 'text-red-600'
    },
    {
      label: 'Today',
      value: filteredLogs.filter(l => {
        const ts = l.timestamp || l.Timestamp;
        return ts && new Date(ts).toDateString() === new Date().toDateString();
      }).length,
      color: 'text-blue-600'
    }
  ];

  return (
    <div>
      <PageHeader title="Audit Logs" subtitle={`${filteredLogs.length} entries`}>
        <Btn variant="ghost" icon={RefreshCw} onClick={load}>Refresh</Btn>
        <Btn variant="ghost" icon={Download} onClick={exportLogs}>Export</Btn>
        <Btn variant="danger" icon={Trash2} onClick={purge}>Purge</Btn>
      </PageHeader>

      <Card className="mb-4 p-3">
        <div className="flex flex-wrap gap-3">
          <Select value={filterDevice} onChange={e => setFilterDevice(e.target.value)}>
            <option value="">All Devices</option>
            {devices.map(d => <option key={d.deviceId || d.DeviceId} value={d.deviceId || d.DeviceId}>{d.deviceId || d.DeviceId}</option>)}
          </Select>
          <Input placeholder="User ID" value={filterUser} onChange={e => setFilterUser(e.target.value)} className="w-40" />
          <input type="date" className="text-sm border rounded px-2 py-1" value={filterDate} onChange={e => setFilterDate(e.target.value)} />
          <Btn size="sm" variant="ghost" onClick={() => { setFilterDevice(''); setFilterUser(''); setFilterDate(''); }}>Reset</Btn>
        </div>
        <p className="text-xs text-gray-400 mt-2">
          Auto-refresh every 30s · Last: {lastRefresh ? lastRefresh.toLocaleTimeString('fr-FR') : '—'}
        </p>
      </Card>

      <div className="flex gap-2 mb-4">
        {CATEGORIES.map(cat => (
          <button
            key={cat}
            onClick={() => setActiveCategory(cat)}
            className={`px-3 py-1.5 rounded-lg text-sm font-medium transition-colors ${
              activeCategory === cat
                ? 'bg-blue-600 text-white'
                : 'bg-gray-100 text-gray-600 hover:bg-gray-200'
            }`}
          >
            {cat}
          </button>
        ))}
      </div>

      <div className="grid grid-cols-1 md:grid-cols-4 gap-4 mb-4">
        {stats.map(({ label, value, color }) => (
          <div key={label} className="bg-white rounded-xl border border-gray-200 p-4">
            <p className="text-xs text-gray-500 mb-1">{label}</p>
            <p className={`text-2xl font-bold ${color}`}>{value}</p>
          </div>
        ))}
      </div>

      <div className="flex items-center justify-between mb-3 px-1">
        <p className="text-sm text-gray-500">
          Showing <span className="font-medium text-gray-800">{displayedLogs.length}</span> of <span className="font-medium text-gray-800">{logs.length}</span> entries
        </p>
        {displayedLogs.length !== logs.length && (
          <button onClick={handleResetFilters} className="text-xs text-blue-600 hover:underline">
            Clear filters
          </button>
        )}
      </div>

      <Card>
        {loading && <div className="p-4"><Spinner /></div>}
        <div className="overflow-x-auto">
          <table className="w-full">
            <thead className="bg-gray-50">
              <tr>
                {['Time', 'Device', 'User', 'Action', 'Details'].map(h => (
                  <th key={h} className="px-4 py-3 text-left text-xs font-medium text-gray-500 uppercase tracking-wide">{h}</th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {displayedLogs.length === 0 ? (
                <tr>
                  <td colSpan={5} className="py-16 text-center">
                    <div className="flex flex-col items-center gap-2">
                      <div className="w-12 h-12 rounded-full bg-gray-100 flex items-center justify-center">
                        <FileText size={20} className="text-gray-400" />
                      </div>
                      <p className="text-gray-500 font-medium">No audit logs</p>
                      <p className="text-xs text-gray-400">
                        {logs.length > 0 ? 'No results for current filters' : 'Logs will appear here when devices are used'}
                      </p>
                    </div>
                  </td>
                </tr>
              ) : displayedLogs.map((log, i) => {
                const timestamp = log.timestamp || log.Timestamp;
                const deviceId = log.deviceId || log.DeviceId;
                const userId = log.userId || log.UserId;
                const action = log.action || log.Action;
                const details = log.details || log.Details || log.description || '';
                return (
                  <tr key={i} className="hover:bg-gray-50">
                    <td className="px-4 py-3 text-sm text-gray-600">
                      <div title={getRelativeTime(timestamp)} className="cursor-default">
                        {formatTimestamp(log)}
                      </div>
                    </td>
                    <td className="px-4 py-3">{shortDeviceId(deviceId)}</td>
                    <td className="px-4 py-3 text-sm text-gray-800">
                      <div>
                        <p className="font-medium">{resolveUserName(deviceId, userId)}</p>
                        {userId ? <p className="text-xs text-gray-400">ID: {userId}</p> : null}
                      </div>
                    </td>
                    <td className="px-4 py-3 text-sm font-medium text-gray-800">
                      <ActionBadge action={action} />
                    </td>
                    <td className="px-4 py-3">
                      <VerifyModeIcon mode={details} />
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </Card>

      {toast && <Toast message={toast.message} type={toast.type} onClose={() => setToast(null)} />}
    </div>
  );
}
