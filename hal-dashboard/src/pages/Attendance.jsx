import { useEffect, useState, useCallback, useMemo, useRef } from 'react';
import { useParams } from 'react-router-dom';
import { Calendar, RefreshCw, Trash2, Download, BarChart3, X, Clock, AlertTriangle, Users, TrendingUp, LogIn, Monitor, ChevronLeft, ChevronRight, FileText } from 'lucide-react';
import { attendanceApi, devicesApi, usersApi, cacheApi } from '../services/api';
import { useDeviceCache } from '../context/DeviceContext';
import { Btn, Card, Select, Modal, Spinner } from '../components/ui';
import { useToast } from '../hooks/useToast';
import { BarChart, Bar, XAxis, YAxis, CartesianGrid, Tooltip, ResponsiveContainer } from 'recharts';
import { jsPDF } from 'jspdf';
import autoTable from 'jspdf-autotable';

const PAGE_SIZE = 50;

const STORAGE_KEY = 'attendance:selectedDevice';

// Avatar with initials and deterministic color
const AVATAR_COLORS = [
  ['#dbeafe','#1d4ed8'], ['#dcfce7','#15803d'], ['#fef3c7','#b45309'],
  ['#fce7f3','#be185d'], ['#ede9fe','#6d28d9'], ['#ffedd5','#c2410c'],
  ['#cffafe','#0e7490'], ['#f0fdf4','#166534'],
];
function Avatar({ name, userId }) {
  const idx = Math.abs(String(userId).split('').reduce((a, c) => a + c.charCodeAt(0), 0)) % AVATAR_COLORS.length;
  const [bg, fg] = AVATAR_COLORS[idx];
  const initials = name
    ? name.trim().split(/\s+/).map(w => w[0]).slice(0, 2).join('').toUpperCase()
    : String(userId).slice(0, 2).toUpperCase();
  return (
    <span style={{ background: bg, color: fg }}
      className="inline-flex items-center justify-center w-9 h-9 rounded-full text-xs font-bold flex-shrink-0">
      {initials}
    </span>
  );
}

// Color-coded pill badge for status
function StatusPill({ status }) {
  const s = String(status || '').toLowerCase();
  const isIn = s.includes('in') || s === 'checkin' || s === 'check-in' || s === '0';
  return (
    <span className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold border ${
      isIn
        ? 'bg-green-50 dark:bg-green-900/30 text-green-700 dark:text-green-400 border-green-200 dark:border-green-700'
        : 'bg-red-50 dark:bg-red-900/30 text-red-600 dark:text-red-400 border-red-200 dark:border-red-700'
    }`}>
      <span className={`w-1.5 h-1.5 rounded-full ${isIn ? 'bg-green-500' : 'bg-red-500'}`} />
      {isIn ? 'Check-in' : 'Check-out'}
    </span>
  );
}

// Summary stat card
function StatCard({ icon: Icon, label, value, sub, color = 'text-gray-800', small = false }) {
  return (
    <div className="bg-white border border-gray-200 rounded-xl p-5 flex flex-col gap-1 min-w-0">
      <div className="flex items-center gap-2 text-gray-400 text-xs font-medium uppercase tracking-wide mb-1">
        <Icon size={14} /> {label}
      </div>
      <p className={`font-bold break-all leading-tight ${small ? 'text-sm' : 'text-3xl'} ${color}`}>{value}</p>
      {sub && <p className="text-xs text-gray-500">{sub}</p>}
    </div>
  );
}

// Quick-pick chip
function Chip({ label, active, onClick }) {
  return (
    <button onClick={onClick}
      className={`px-3 py-1.5 rounded-full text-sm font-medium transition-colors border ${
        active
          ? 'bg-blue-600 text-white border-blue-600'
          : 'bg-white text-gray-600 border-gray-300 hover:border-blue-400 hover:text-blue-600'
      }`}>
      {label}
    </button>
  );
}

const today = () => new Date().toISOString().split('T')[0];
const daysAgo = (n) => { const d = new Date(); d.setDate(d.getDate() - n); return d.toISOString().split('T')[0]; };
const CHIPS = [
  { label: 'Today',      start: () => today(),     end: () => today() },
  { label: 'Yesterday',  start: () => daysAgo(1),  end: () => daysAgo(1) },
  { label: 'Last 7 days',start: () => daysAgo(6),  end: () => today() },
  { label: 'This month', start: () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth()+1).padStart(2,'0')}-01`; }, end: () => today() },
  { label: 'Custom',     start: null, end: null },
];

export default function Attendance() {
  const { deviceId: paramId } = useParams();
  const { getCached, setCached, queueRequest } = useDeviceCache();
  const [devices, setDevices]   = useState([]);
  const [selected, setSelected] = useState(() => paramId || sessionStorage.getItem(STORAGE_KEY) || '');
  const [usingCachedData, setUsingCachedData] = useState(false);
  const [loadError, setLoadError] = useState(null);
  const [logs, setLogs]   = useState(() => { const id = paramId || ''; return id ? (getCached(id, 'attendance') || []) : []; });
  const [users, setUsers] = useState(() => { const id = paramId || ''; return id ? (getCached(id, 'users') || []) : []; });
  const [loading, setLoading] = useState(false);
  const toastApi = useToast();

  // Filter state
  const [activeChip, setActiveChip] = useState(''); // chip label or ''
  const [startDate, setStartDate]   = useState('');
  const [endDate, setEndDate]       = useState('');
  const [statusFilter, setStatusFilter] = useState('all');  // all | checkin | checkout
  const [userFilter, setUserFilter]     = useState('');

  // Pagination
  const [page, setPage] = useState(1);

  // Graph modal
  const [showGraphModal, setShowGraphModal]  = useState(false);
  const [selectedUser, setSelectedUser]      = useState(null);
  const [userGraphData, setUserGraphData]    = useState([]);
  const [graphDateRange, setGraphDateRange]  = useState({ start: '', end: '' });

  const mountedRef  = useRef(true);
  const loadingRef  = useRef(false);

  const notify = (m, t = 'success') => {
    if (t === 'error') toastApi.error(m);
    else if (t === 'warning') toastApi.warning(m);
    else toastApi.success(m);
  };

  // userId → name map
  const userMap = useMemo(() => {
    const map = {};
    users.forEach(u => {
      const id = u.id || u.Id || u.userId || u.UserId;
      const name = u.name || u.Name || u.fullName || u.FullName;
      if (id != null) map[String(id)] = name || `User ${id}`;
    });
    return map;
  }, [users]);

  const getUserName = useCallback((userId, log) => {
    const inline = log?.userName || log?.UserName || log?.name || log?.Name;
    if (inline) return inline;
    return userMap[String(userId)] || `User ${userId}`;
  }, [userMap]);

  // ── Load devices ─────────────────────────────────────────────────────────────
  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (!mountedRef.current) return;
      const list = Array.isArray(r?.data) ? r.data : [];
      setDevices(list);
      if (list.length > 0)
        setSelected(prev => prev || paramId || sessionStorage.getItem(STORAGE_KEY) || list[0].deviceId || list[0].DeviceId);
    }).catch(() => {});
  }, [paramId]);

  useEffect(() => { if (selected) sessionStorage.setItem(STORAGE_KEY, selected); }, [selected]);

  // ── Load attendance ───────────────────────────────────────────────────────────
  const loadAttendance = useCallback(async (deviceId, forceRefresh = false) => {
    if (!deviceId || loadingRef.current) return;
    if (!forceRefresh) {
      const cached = getCached(deviceId, 'attendance');
      if (Array.isArray(cached)) {
        setLogs(cached);
        const cu = getCached(deviceId, 'users');
        if (Array.isArray(cu)) setUsers(cu);
        setLoadError(null);
        return;
      }
    }
    loadingRef.current = true;
    setLoading(true);
    try {
      const logsResponse = await queueRequest(deviceId, () => attendanceApi.getAll(deviceId));
      if (!mountedRef.current) return;
      if (logsResponse?.success === false) {
        const mem = getCached(deviceId, 'attendance');
        if (Array.isArray(mem)) { setLogs(mem); setUsingCachedData(true); setLoadError(logsResponse?.message); return; }
        const be = await cacheApi.getLogs(deviceId);
        if (Array.isArray(be?.data)) { setLogs(be.data); setCached(deviceId, 'attendance', be.data); setUsingCachedData(true); setLoadError(logsResponse?.message); return; }
        setLoadError(logsResponse?.message || 'Failed to load attendance');
        return;
      }
      const d = logsResponse?.data;
      const newData = Array.isArray(d) ? d : Array.isArray(d?.logs) ? d.logs : Array.isArray(d?.Logs) ? d.Logs : (logsResponse?.success && d !== undefined ? d : Array.isArray(logsResponse) ? logsResponse : null);
      if (Array.isArray(newData)) { setLogs(newData); setCached(deviceId, 'attendance', newData); setUsingCachedData(false); setLoadError(null); }

      const ur = await queueRequest(deviceId, () => usersApi.getAll(deviceId));
      if (!mountedRef.current) return;
      if (ur?.success !== false) {
        const ud = ur?.data;
        const nu = Array.isArray(ud) ? ud : Array.isArray(ud?.users) ? ud.users : Array.isArray(ud?.Users) ? ud.Users : null;
        if (Array.isArray(nu)) { setUsers(nu); setCached(deviceId, 'users', nu); }
      } else {
        const cu = getCached(deviceId, 'users');
        if (Array.isArray(cu)) setUsers(cu);
      }
    } catch (e) {
      const mem = getCached(deviceId, 'attendance');
      if (Array.isArray(mem)) { setLogs(mem); setUsingCachedData(true); setLoadError('Using cached attendance'); }
      else {
        try {
          const be = await cacheApi.getLogs(deviceId);
          if (Array.isArray(be?.data)) { setLogs(be.data); setCached(deviceId, 'attendance', be.data); setUsingCachedData(true); setLoadError('Using backend cached attendance'); }
          else setLoadError(e?.message || 'Failed to load attendance');
        } catch { setLoadError(e?.message || 'Failed to load attendance'); }
      }
    } finally {
      if (mountedRef.current) setLoading(false);
      loadingRef.current = false;
    }
  }, [getCached, setCached, queueRequest]);

  useEffect(() => {
    if (!selected) { setLogs([]); setUsers([]); setUsingCachedData(false); return; }
    const cl = getCached(selected, 'attendance');
    if (Array.isArray(cl)) setLogs(cl);
    const cu = getCached(selected, 'users');
    if (Array.isArray(cu)) setUsers(cu);
    mountedRef.current = true;
    loadingRef.current = false;
    loadAttendance(selected, false);
    return () => { mountedRef.current = false; loadingRef.current = false; };
  }, [selected, loadAttendance, getCached]);

  // ── Actions ───────────────────────────────────────────────────────────────────
  const refresh = () => { if (!selected) return; loadingRef.current = false; loadAttendance(selected, true); };

  async function clearLogs() {
    if (!confirm('Clear all attendance logs on this device?')) return;
    try {
      const r = await attendanceApi.clear(selected);
      if (r?.success) {
        notify('Logs cleared');
        setLogs([]);
        setCached(selected, 'attendance', []);
        refresh();
      } else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  // ── Chip selection ────────────────────────────────────────────────────────────
  function applyChip(chip) {
    setActiveChip(chip.label);
    if (chip.label === 'Custom') return; // keep existing custom dates
    setStartDate(chip.start());
    setEndDate(chip.end());
  }

  function resetFilters() {
    setActiveChip('');
    setStartDate('');
    setEndDate('');
    setStatusFilter('all');
    setUserFilter('');
  }

  // ── Filtering ─────────────────────────────────────────────────────────────────
  const filtered = useMemo(() => {
    let r = logs;
    if (startDate && endDate) {
      r = r.filter(l => {
        const d = (l.timestamp || l.time || '').split('T')[0];
        return d >= startDate && d <= endDate;
      });
    }
    if (statusFilter !== 'all') {
      r = r.filter(l => {
        const s = String(l.status || l.state || '').toLowerCase();
        const isIn = s.includes('in') || s === 'checkin' || s === '0';
        return statusFilter === 'checkin' ? isIn : !isIn;
      });
    }
    if (userFilter) {
      r = r.filter(l => {
        const uid = String(l.userId || l.userID || l.UserId || '');
        const name = getUserName(uid, l).toLowerCase();
        return uid.includes(userFilter) || name.includes(userFilter.toLowerCase());
      });
    }
    return r;
  }, [logs, startDate, endDate, statusFilter, userFilter, getUserName]);

  // ── Summary stats ─────────────────────────────────────────────────────────────
  const todayStr = today();
  const stats = useMemo(() => {
    const activeSet = new Set();
    let checkInsToday = 0;
    filtered.forEach(l => {
      const uid = String(l.userId || l.userID || l.UserId || '');
      activeSet.add(uid);
      const d = (l.timestamp || l.time || '').split('T')[0];
      const s = String(l.status || l.state || '').toLowerCase();
      const isIn = s.includes('in') || s === 'checkin' || s === '0';
      if (d === todayStr && isIn) checkInsToday++;
    });
    return { total: filtered.length, activeUsers: activeSet.size, checkInsToday };
  }, [filtered, todayStr]);

  const selectedDeviceLabel = useMemo(() => {
    const d = devices.find(d => (d.deviceId || d.DeviceId) === selected);
    if (!d) return selected ? selected.replace(/_/g, '_\u200B') : '—';
    const id = d.deviceId || d.DeviceId || '';
    const parts = id.split('_');
    return parts.length >= 2 ? `${parts[0]}_${parts[1]}` : id;
  }, [devices, selected]);

  // ── User stats for the ranked list ───────────────────────────────────────────
  const userStats = useMemo(() => {
    const map = {};
    filtered.forEach(l => {
      const uid = String(l.userId || l.userID || l.UserId || 'Unknown');
      const name = getUserName(uid, l);
      if (!map[uid]) map[uid] = { userId: uid, userName: name, count: 0, logs: [] };
      map[uid].count++;
      map[uid].logs.push(l);
    });
    return Object.values(map).sort((a, b) => b.count - a.count);
  }, [filtered, getUserName]);

  const maxCount = userStats[0]?.count || 1;

  // ── Graph modal ───────────────────────────────────────────────────────────────
  const prepareUserGraph = (user) => {
    setSelectedUser(user);
    let ul = user.logs;
    if (graphDateRange.start && graphDateRange.end)
      ul = ul.filter(l => { const d = (l.timestamp || l.time || '').split('T')[0]; return d >= graphDateRange.start && d <= graphDateRange.end; });
    const byDate = {};
    ul.forEach(l => { const d = (l.timestamp || l.time || '').split('T')[0]; if (!byDate[d]) byDate[d] = 0; byDate[d]++; });
    setUserGraphData(Object.entries(byDate).map(([date, count]) => ({ date, count })).sort((a, b) => a.date.localeCompare(b.date)));
    setShowGraphModal(true);
  };

  // ── Export PDF ────────────────────────────────────────────────────────────────
  const exportPDF = () => {
    const doc = new jsPDF({ orientation: 'landscape', unit: 'pt', format: 'a4' });
    const rows = filtered.map(l => {
      const [date, time] = (l.timestamp || l.time || '').split('T');
      const uid = l.userId || l.userID || l.UserId || '—';
      return [date || '—', time ? time.split('.')[0] : '—', String(uid), getUserName(uid, l), l.status || l.state || 'Check-in', selected];
    });
    doc.setFontSize(14); doc.text(`Attendance Report — ${selected}`, 40, 36);
    doc.setFontSize(10); doc.text(`Generated: ${new Date().toLocaleString()}  |  Rows: ${rows.length}`, 40, 54);
    autoTable(doc, { head: [['Date','Time','User ID','Name','Status','Device']], body: rows, startY: 70, styles: { fontSize: 9, cellPadding: 4 }, headStyles: { fillColor: [37, 99, 235] } });
    doc.save(`attendance-${selected}-${todayStr}.pdf`);
    notify('PDF exported');
  };

  // Reset page when filters change
  const filteredWithReset = useMemo(() => { setPage(1); return filtered; }, [filtered]);
  const totalPages = Math.max(1, Math.ceil(filteredWithReset.length / PAGE_SIZE));
  const paginated = filteredWithReset.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE);

  // ── CSV export ────────────────────────────────────────────────────────────────
  const exportCSV = () => {
    const header = ['Date', 'Time', 'User ID', 'Name', 'Status', 'Verify Mode', 'Device'];
    const rows = filtered.map(l => {
      const [date, time] = (l.timestamp || l.time || '').split('T');
      const uid = l.userId || l.userID || l.UserId || '';
      const verifyMode = l.verifyMode || l.VerifyMode || '';
      return [date || '', time ? time.split('.')[0] : '', String(uid), getUserName(uid, l), l.status || l.state || 'Check-in', verifyMode, selected];
    });
    const csv = [header, ...rows].map(r => r.map(v => `"${String(v).replace(/"/g, '""')}"`).join(',')).join('\n');
    const blob = new Blob([csv], { type: 'text/csv' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a'); a.href = url; a.download = `attendance-${selected}-${todayStr}.csv`; a.click();
    URL.revokeObjectURL(url);
    notify('CSV exported');
  };

  const hasFilters = startDate || endDate || statusFilter !== 'all' || userFilter;

  return (
    <div className="space-y-4">

      {/* Stale data banner */}
      {!loading && usingCachedData && logs.length > 0 && (
        <div className="flex items-start gap-3 bg-yellow-50 border border-yellow-200 rounded-xl px-4 py-3">
          <AlertTriangle size={16} className="text-yellow-500 mt-0.5 flex-shrink-0" />
          <p className="text-sm text-yellow-800">
            <span className="font-medium">Cached data</span> — device timed out. Check ZKTeco Bridge connection.
          </p>
        </div>
      )}

      {/* ── Top bar ─────────────────────────────────────────────────── */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-gray-900">Attendance</h1>
          <p className="text-sm text-gray-500">{filtered.length} records{hasFilters ? ' (filtered)' : ''}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Select value={selected} onChange={e => setSelected(e.target.value)} className="text-sm">
            <option value="">Select device…</option>
            {devices.map(d => { const id = d.deviceId || d.DeviceId; return <option key={id} value={id}>{id}</option>; })}
          </Select>
          <Btn variant="ghost" icon={RefreshCw} onClick={refresh} disabled={loading}>Refresh</Btn>
          <Btn variant="ghost" icon={FileText} onClick={exportCSV} disabled={!filtered.length}>CSV</Btn>
          <Btn variant="ghost" icon={Download} onClick={exportPDF} disabled={!filtered.length}>PDF</Btn>
          <Btn variant="danger" icon={Trash2} onClick={clearLogs} disabled={!logs.length}>Clear</Btn>
        </div>
      </div>

      {/* ── 1 · Summary cards ───────────────────────────────────────── */}
      <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
        <StatCard icon={TrendingUp} label="Total records"   value={stats.total}        sub="filtered view"       />
        <StatCard icon={Users}      label="Active users"    value={stats.activeUsers}   sub="this period"         color="text-blue-600" />
        <StatCard icon={LogIn}      label="Check-ins today" value={stats.checkInsToday} sub={stats.checkInsToday > 0 ? `↑ today` : 'none today'} color="text-green-600" />
        <StatCard icon={Monitor}    label="Device"          value={selectedDeviceLabel || '—'} sub={selected ? '' : 'no device selected'} small />
      </div>

      {loadError && (
        <div className="px-4 py-3 bg-red-50 border border-red-200 rounded-xl text-sm text-red-700">{loadError}</div>
      )}

      {/* ── 4 · Quick-pick filter bar ────────────────────────────────── */}
      <Card>
        <div className="px-4 py-3 space-y-3">
          {/* Chips row */}
          <div className="flex flex-wrap items-center gap-2">
            {CHIPS.map(chip => (
              <Chip key={chip.label} label={chip.label} active={activeChip === chip.label} onClick={() => applyChip(chip)} />
            ))}
            {hasFilters && (
              <button onClick={resetFilters} className="ml-2 text-xs text-gray-400 hover:text-gray-600 underline">Reset</button>
            )}
          </div>

          {/* Custom date pickers (only shown when Custom chip active or manual edit) */}
          {(activeChip === 'Custom' || (!activeChip && (startDate || endDate))) && (
            <div className="flex flex-wrap items-center gap-3">
              <div className="flex items-center gap-2">
                <span className="text-xs text-gray-500">From</span>
                <input type="date" className="text-sm border rounded-lg px-2 py-1 focus:outline-none focus:ring-2 focus:ring-blue-400"
                  value={startDate} onChange={e => setStartDate(e.target.value)} />
              </div>
              <span className="text-gray-300">→</span>
              <div className="flex items-center gap-2">
                <span className="text-xs text-gray-500">To</span>
                <input type="date" className="text-sm border rounded-lg px-2 py-1 focus:outline-none focus:ring-2 focus:ring-blue-400"
                  value={endDate} onChange={e => setEndDate(e.target.value)} />
              </div>
            </div>
          )}

          {/* Secondary filters */}
          <div className="flex flex-wrap items-center gap-3 pt-1 border-t border-gray-100">
            <select value={statusFilter} onChange={e => setStatusFilter(e.target.value)}
              className="text-sm border rounded-lg px-2 py-1.5 text-gray-600 focus:outline-none focus:ring-2 focus:ring-blue-400">
              <option value="all">All statuses</option>
              <option value="checkin">Check-in only</option>
              <option value="checkout">Check-out only</option>
            </select>
            <input type="text" placeholder="Search user…" value={userFilter} onChange={e => setUserFilter(e.target.value)}
              className="text-sm border rounded-lg px-3 py-1.5 w-40 focus:outline-none focus:ring-2 focus:ring-blue-400" />
          </div>
        </div>
      </Card>

      {/* ── 2 · User list with avatars + progress bars ──────────────── */}
      <Card>
        <div className="px-4 py-3 border-b border-gray-100 flex items-center justify-between">
          <h2 className="font-semibold text-gray-800 flex items-center gap-2">
            <Users size={15} className="text-gray-400" /> Attendance by User
          </h2>
          <span className="text-xs text-gray-400">{userStats.length} users</span>
        </div>

        {loading && userStats.length === 0 && <div className="flex justify-center py-8"><Spinner /></div>}

        {!loading && userStats.length === 0 && (
          <div className="py-12 text-center text-gray-400 text-sm">No attendance data for the selected period</div>
        )}

        {userStats.length > 0 && (
          <div className="divide-y divide-gray-50 max-h-72 overflow-auto">
            {userStats.map((user, i) => (
              <div key={user.userId} className="flex items-center gap-4 px-4 py-3 hover:bg-gray-50 transition-colors">
                {/* Rank */}
                <span className="text-xs font-bold text-gray-300 w-5 text-center flex-shrink-0">#{i + 1}</span>

                {/* Avatar */}
                <Avatar name={user.userName} userId={user.userId} />

                {/* Name + bar */}
                <div className="flex-1 min-w-0">
                  <div className="flex items-center justify-between mb-1">
                    <div>
                      <span className="text-sm font-semibold text-gray-800">{user.userName}</span>
                      <span className="text-xs text-gray-400 ml-2">ID: {user.userId}</span>
                    </div>
                    <span className="text-sm font-bold text-gray-700 ml-4">{user.count}</span>
                  </div>
                  {/* Inline progress bar */}
                  <div className="h-2 w-full bg-gray-100 rounded-full overflow-hidden">
                    <div
                      className="h-full rounded-full transition-all duration-500"
                      style={{
                        width: `${(user.count / maxCount) * 100}%`,
                        background: AVATAR_COLORS[Math.abs(String(user.userId).split('').reduce((a,c)=>a+c.charCodeAt(0),0)) % AVATAR_COLORS.length][1]
                      }}
                    />
                  </div>
                </div>

                {/* Graph button */}
                <button onClick={() => prepareUserGraph(user)}
                  className="text-xs text-gray-400 hover:text-blue-600 border border-gray-200 hover:border-blue-300 px-3 py-1 rounded-lg transition-colors flex-shrink-0">
                  View graph
                </button>
              </div>
            ))}
          </div>
        )}
      </Card>

      {/* ── 3 · Detailed logs with pill badges + row hover ──────────── */}
      <Card>
        <div className="px-4 py-3 border-b border-gray-100 flex items-center gap-2">
          <Calendar size={15} className="text-gray-400" />
          <span className="font-semibold text-gray-800">Detailed Logs</span>
        </div>

        {!selected && (
          <div className="py-16 text-center text-gray-400 text-sm">Select a device to view logs</div>
        )}

        {selected && loading && filteredWithReset.length === 0 && (
          <div className="flex justify-center py-8"><Spinner /></div>
        )}

        {selected && !loading && filteredWithReset.length === 0 && (
          <div className="py-16 text-center">
            <Calendar size={32} className="mx-auto mb-2 text-gray-200" />
            <p className="text-gray-400 text-sm">No records found</p>
          </div>
        )}

        {selected && filteredWithReset.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide">
                  <th className="px-4 py-3 text-left">Date</th>
                  <th className="px-4 py-3 text-left">Time</th>
                  <th className="px-4 py-3 text-left">User</th>
                  <th className="px-4 py-3 text-left">Status</th>
                  <th className="px-4 py-3 text-left">Verify Mode</th>
                  <th className="px-4 py-3 text-left">Device</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-50">
                {paginated.map((l, i) => {
                  const [date, time] = (l.timestamp || l.time || '').split('T');
                  const uid = l.userId || l.userID || l.UserId || '—';
                  const name = getUserName(uid, l);
                  const verifyMode = l.verifyMode || l.VerifyMode || '—';
                  return (
                    <tr key={i} className="hover:bg-blue-50/40 transition-colors cursor-default">
                      <td className="px-4 py-3 text-gray-700 font-mono text-xs">{date || '—'}</td>
                      <td className="px-4 py-3">
                        <span className="flex items-center gap-1.5 text-gray-700 font-mono text-xs tabular-nums">
                          <Clock size={12} className="text-gray-300" />
                          {time ? time.split('.')[0] : '—'}
                        </span>
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex items-center gap-2">
                          <Avatar name={name} userId={uid} />
                          <div>
                            <p className="font-medium text-gray-800 text-sm">{name}</p>
                            <p className="text-xs text-gray-400">ID: {uid}</p>
                          </div>
                        </div>
                      </td>
                      <td className="px-4 py-3">
                        <StatusPill status={l.status || l.state} />
                      </td>
                      <td className="px-4 py-3 text-xs text-gray-500">{verifyMode}</td>
                      <td className="px-4 py-3 text-xs text-gray-400 truncate max-w-[140px]">{selected}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        {/* Pagination */}
        {totalPages > 1 && (
          <div className="flex items-center justify-between px-4 py-3 border-t border-gray-100">
            <span className="text-xs text-gray-400">
              Page {page} of {totalPages} · {filteredWithReset.length} records
            </span>
            <div className="flex items-center gap-1">
              <button
                disabled={page === 1}
                onClick={() => setPage(p => p - 1)}
                className="p-1.5 rounded-lg text-gray-400 hover:text-gray-700 hover:bg-gray-100 disabled:opacity-30 disabled:cursor-not-allowed transition-colors">
                <ChevronLeft size={16} />
              </button>
              {Array.from({ length: Math.min(totalPages, 7) }, (_, i) => {
                const p = totalPages <= 7 ? i + 1 : page <= 4 ? i + 1 : page >= totalPages - 3 ? totalPages - 6 + i : page - 3 + i;
                return (
                  <button key={p} onClick={() => setPage(p)}
                    className={`w-7 h-7 rounded-lg text-xs font-medium transition-colors ${page === p ? 'bg-blue-600 text-white' : 'text-gray-500 hover:bg-gray-100'}`}>
                    {p}
                  </button>
                );
              })}
              <button
                disabled={page === totalPages}
                onClick={() => setPage(p => p + 1)}
                className="p-1.5 rounded-lg text-gray-400 hover:text-gray-700 hover:bg-gray-100 disabled:opacity-30 disabled:cursor-not-allowed transition-colors">
                <ChevronRight size={16} />
              </button>
            </div>
          </div>
        )}
      </Card>

      {/* ── Graph modal ──────────────────────────────────────────────── */}
      {showGraphModal && selectedUser && (
        <Modal onClose={() => setShowGraphModal(false)}>
          <div className="w-full max-w-3xl">
            <div className="flex items-center justify-between mb-4">
              <div className="flex items-center gap-3">
                <Avatar name={selectedUser.userName} userId={selectedUser.userId} />
                <div>
                  <h3 className="font-semibold text-gray-800">{selectedUser.userName}</h3>
                  <p className="text-xs text-gray-400">Attendance over time</p>
                </div>
              </div>
              <button onClick={() => setShowGraphModal(false)} className="text-gray-400 hover:text-gray-600 p-1 rounded">
                <X size={18} />
              </button>
            </div>

            <div className="flex items-center gap-3 mb-4 p-3 bg-gray-50 rounded-lg">
              <span className="text-xs text-gray-500">Period:</span>
              <input type="date" className="text-sm border rounded px-2 py-1"
                value={graphDateRange.start} onChange={e => setGraphDateRange(p => ({ ...p, start: e.target.value }))} />
              <span className="text-gray-300">→</span>
              <input type="date" className="text-sm border rounded px-2 py-1"
                value={graphDateRange.end} onChange={e => setGraphDateRange(p => ({ ...p, end: e.target.value }))} />
              <button onClick={() => { setGraphDateRange({ start: '', end: '' }); prepareUserGraph(selectedUser); }}
                className="text-xs text-gray-400 hover:text-gray-600 underline">Reset</button>
              <Btn size="sm" onClick={() => prepareUserGraph(selectedUser)}>Apply</Btn>
            </div>

            <div className="h-80">
              {userGraphData.length > 0 ? (
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={userGraphData}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#f0f0f0" />
                    <XAxis dataKey="date" tick={{ fontSize: 11 }} tickFormatter={v => new Date(v).toLocaleDateString()} />
                    <YAxis tick={{ fontSize: 11 }} allowDecimals={false} />
                    <Tooltip formatter={v => [`${v} records`, 'Attendance']} labelFormatter={l => new Date(l).toLocaleDateString()} />
                    <Bar dataKey="count" fill="#2563eb" radius={[4, 4, 0, 0]} />
                  </BarChart>
                </ResponsiveContainer>
              ) : (
                <div className="flex items-center justify-center h-full text-gray-400 text-sm">
                  <div className="text-center">
                    <BarChart3 size={32} className="mx-auto mb-2 text-gray-200" />
                    No data for this period
                  </div>
                </div>
              )}
            </div>

            <p className="mt-3 text-xs text-gray-400 text-center">
              {userGraphData.reduce((s, d) => s + d.count, 0)} total records · {userGraphData.length} active days
            </p>
          </div>
        </Modal>
      )}

    </div>
  );
}

