import { useEffect, useState, useCallback, useRef } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import {
  ArrowLeft, Cpu, Power, Users, Calendar, Settings, Activity,
  Fingerprint, Clock, Filter, Bell, AlertTriangle,
  Copy, Check, MoreHorizontal, RefreshCw, RotateCcw, Edit2, Trash2,
  ChevronRight, DoorOpen, Terminal, Zap, Info,
} from 'lucide-react';
import { apiService, usersApi, attendanceApi, devicesApi, doorsApi } from '../services/api';
import { useDeviceCache } from '../context/DeviceContext';
import { useAttendanceEvents } from '../hooks/useSignalR';

const PAGE_REQUEST_TIMEOUT = 300000;

function parseArray(response) {
  if (!response) return null;
  const d = response.data ?? response;
  if (Array.isArray(d)) return d;
  if (Array.isArray(d?.users)) return d.users;
  if (Array.isArray(d?.Users)) return d.Users;
  if (Array.isArray(d?.logs)) return d.logs;
  if (Array.isArray(d?.Logs)) return d.Logs;
  if (response.success && Array.isArray(response.data)) return response.data;
  return null;
}

// ── Helpers ───────────────────────────────────────────────────────────────────

function formatDate(d) {
  return new Date(d).toLocaleString('fr-FR', {
    day: '2-digit', month: '2-digit', year: 'numeric',
    hour: '2-digit', minute: '2-digit',
  });
}

function formatDateShort(d) {
  if (!d) return '—';
  const dt = new Date(d);
  if (isNaN(dt)) return '—';
  return dt.toLocaleDateString('en-US', { month: 'short', day: '2-digit', year: 'numeric' })
    + ' · ' + dt.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', hour12: false });
}

function timeAgo(raw) {
  if (!raw) return null;
  const diff = Date.now() - new Date(raw).getTime();
  if (diff < 60000) return 'just now';
  if (diff < 3600000) return `${Math.floor(diff / 60000)}m ago`;
  if (diff < 86400000) return `${Math.floor(diff / 3600000)}h ago`;
  return `${Math.floor(diff / 86400000)}d ago`;
}

function formatUptime(startTs) {
  if (!startTs) return null;
  const diff = Date.now() - new Date(startTs).getTime();
  const h = Math.floor(diff / 3600000);
  const m = Math.floor((diff % 3600000) / 60000);
  return h > 0 ? `${h}h ${m}m` : `${m}m`;
}

// ── Copy chip ─────────────────────────────────────────────────────────────────
function CopyChip({ value }) {
  const [copied, setCopied] = useState(false);
  if (!value || value === 'N/A') return null;
  function copy(e) {
    e.stopPropagation();
    navigator.clipboard.writeText(value).then(() => {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    });
  }
  return (
    <button
      onClick={copy}
      title={copied ? 'Copied!' : 'Copy'}
      className="ml-1.5 opacity-0 group-hover:opacity-100 transition-opacity text-gray-300 hover:text-blue-500">
      {copied ? <Check size={12} className="text-green-500" /> : <Copy size={12} />}
    </button>
  );
}

// ── NA value ──────────────────────────────────────────────────────────────────
function NAValue() {
  return (
    <span className="inline-flex items-center gap-1 text-amber-600 text-xs font-medium">
      <AlertTriangle size={11} /> Not available
    </span>
  );
}

// ── Status color ──────────────────────────────────────────────────────────────
function statusCfg(s) {
  const v = String(s || '').toLowerCase();
  if (v === 'online' || v === 'connected' || v === 'healthy')
    return { color: 'text-green-600', dot: 'bg-green-500', label: s || 'Online' };
  if (v === 'offline' || v === 'disconnected')
    return { color: 'text-red-600', dot: 'bg-red-500', label: s || 'Offline' };
  return { color: 'text-amber-600', dot: 'bg-amber-400', label: s || 'Unknown' };
}

// ── ⋯ overflow menu ───────────────────────────────────────────────────────────
function OverflowMenu({ onSync, onRestart, onDelete }) {
  const [open, setOpen] = useState(false);
  const ref = useRef(null);
  useEffect(() => {
    if (!open) return;
    function h(e) { if (ref.current && !ref.current.contains(e.target)) setOpen(false); }
    document.addEventListener('mousedown', h);
    return () => document.removeEventListener('mousedown', h);
  }, [open]);

  return (
    <div className="relative" ref={ref}>
      <button
        onClick={() => setOpen(v => !v)}
        className="p-2 rounded-xl text-gray-400 hover:text-gray-700 hover:bg-gray-100 transition-colors">
        <MoreHorizontal size={18} />
      </button>
      {open && (
        <div className="absolute right-0 z-50 mt-1 w-48 bg-white border border-gray-200 rounded-xl shadow-xl py-1 text-sm">
          <button onClick={() => { setOpen(false); onSync?.(); }}
            className="w-full flex items-center gap-2.5 px-4 py-2.5 text-gray-700 hover:bg-gray-50 transition-colors">
            <RefreshCw size={13} className="text-gray-400" /> Sync device
          </button>
          <button onClick={() => { setOpen(false); onRestart?.(); }}
            className="w-full flex items-center gap-2.5 px-4 py-2.5 text-gray-700 hover:bg-gray-50 transition-colors">
            <RotateCcw size={13} className="text-gray-400" /> Restart
          </button>
          <button onClick={() => { setOpen(false); }}
            className="w-full flex items-center gap-2.5 px-4 py-2.5 text-gray-700 hover:bg-gray-50 transition-colors">
            <Edit2 size={13} className="text-gray-400" /> Edit name
          </button>
          <div className="my-1 border-t border-gray-100" />
          <button onClick={() => { setOpen(false); onDelete?.(); }}
            className="w-full flex items-center gap-2.5 px-4 py-2.5 text-red-600 hover:bg-red-50 transition-colors">
            <Trash2 size={13} /> Delete device
          </button>
        </div>
      )}
    </div>
  );
}

// ── Connection Health sparkline ───────────────────────────────────────────────
function SparkBar({ data = [1, 1, 1, 1, 1, 1, 1] }) {
  const max = Math.max(...data, 1);
  return (
    <div className="flex items-end gap-0.5 h-5">
      {data.map((v, i) => (
        <div
          key={i}
          className={`w-3 rounded-sm ${v / max > 0.8 ? 'bg-green-400' : v / max > 0.4 ? 'bg-amber-400' : 'bg-red-400'}`}
          style={{ height: `${Math.max(10, (v / max) * 100)}%` }}
        />
      ))}
    </div>
  );
}

// ── Main ──────────────────────────────────────────────────────────────────────
export default function DeviceDetail() {
  const { deviceId } = useParams();
  const navigate = useNavigate();
  const { getCached, setCached, getCacheTime, isCacheFresh, invalidate, queueRequest } = useDeviceCache();

  const mountedRef = useRef(true);
  const loadingRef = useRef(false);
  const pageStartRef = useRef(Date.now());

  const [deviceInfo,          setDeviceInfo]          = useState(() => getCached(deviceId, 'info') || null);
  const [users,               setUsers]               = useState(() => getCached(deviceId, 'users') || []);
  const [attendance,          setAttendance]          = useState(() => getCached(deviceId, 'attendance') || []);
  const [doors,               setDoors]               = useState([]);
  const [usersCount,          setUsersCount]          = useState(() => (getCached(deviceId, 'users') || []).length);
  const [attendanceCount,     setAttendanceCount]     = useState(() => (getCached(deviceId, 'attendance') || []).length);
  const [filteredAttendance,  setFilteredAttendance]  = useState([]);
  const [selectedUser,        setSelectedUser]        = useState('all');
  const [dateFrom,            setDateFrom]            = useState('');
  const [dateTo,              setDateTo]              = useState('');
  const [_loading,            setLoading]             = useState(false);
  const [loadingUsers,        setLoadingUsers]        = useState(false);
  const [loadingAttendance,   setLoadingAttendance]   = useState(false);
  const [loadingDoors,        setLoadingDoors]        = useState(false);
  const [usersError,          setUsersError]          = useState(null);
  const [attendanceError,     setAttendanceError]     = useState(null);
  const [connectionDead,      setConnectionDead]      = useState(false);
  const [activeTab,           setActiveTab]           = useState('info');
  const [realtimeEvents,      setRealtimeEvents]      = useState([]);
  const [showRealtimePanel,   setShowRealtimePanel]   = useState(false);
  const [toastMsg,            setToastMsg]            = useState(null);
  const [latency,             setLatency]             = useState(null);

  function notify(msg, type = 'success') {
    setToastMsg({ msg, type });
    setTimeout(() => setToastMsg(null), 2500);
  }

  const handleAttendanceEvent = useCallback((event) => {
    if (!mountedRef.current) return;
    setRealtimeEvents(prev => [{
      id: Date.now(), type: 'attendance',
      userId: event.data?.userId, verifyMode: event.data?.verifyMode,
      state: event.data?.state, timestamp: new Date().toISOString(),
    }, ...prev].slice(0, 50));
  }, []);

  const { isConnected: isRealtimeConnected } = useAttendanceEvents(deviceId, handleAttendanceEvent);

  const loadDoors = useCallback(async () => {
    setLoadingDoors(true);
    try {
      const r = await doorsApi.getAll(deviceId);
      if (r?.success) setDoors(r.data || []);
    } catch { /* ignore */ } finally { setLoadingDoors(false); }
  }, [deviceId]);

  const loadDeviceData = useCallback(async (forceRefresh = false) => {
    if (loadingRef.current) return;
    if (!forceRefresh && isCacheFresh(deviceId)) return;
    loadingRef.current = true;
    const ctl = new AbortController();
    const tid = setTimeout(() => ctl.abort(), PAGE_REQUEST_TIMEOUT);
    try {
      setLoading(true);

      // 1) Info
      const t0 = Date.now();
      const infoRes = await queueRequest(deviceId, () => apiService.getDeviceInfo(deviceId, ctl.signal));
      if (mountedRef.current && infoRes?.data && typeof infoRes.data === 'object') {
        setDeviceInfo(infoRes.data);
        setCached(deviceId, 'info', infoRes.data);
        setLatency(Date.now() - t0);
        setConnectionDead(false);
      }

      // 2) Users
      setLoadingUsers(true);
      const usersRes = await queueRequest(deviceId, () => usersApi.getAll(deviceId, ctl.signal));
      if (!mountedRef.current) return;
      const errCode = String(usersRes?.errorCode || '').toLowerCase();
      if (errCode === 'connect_timeout' || errCode === 'device_busy') {
        setConnectionDead(true);
        setUsersError(errCode === 'device_busy' ? 'Device is busy — will retry' : 'Device disconnected — click Reconnect');
      } else {
        const newUsers = parseArray(usersRes);
        if (Array.isArray(newUsers)) {
          setUsers(newUsers); setUsersCount(newUsers.length);
          setCached(deviceId, 'users', newUsers);
          setUsersError(null); setConnectionDead(false);
        }
      }
      if (mountedRef.current) setLoadingUsers(false);

      await new Promise(r => setTimeout(r, 3000));
      if (!mountedRef.current) return;

      // 3) Attendance
      setLoadingAttendance(true);
      const attRes = await queueRequest(deviceId, () => attendanceApi.getAll(deviceId, ctl.signal));
      if (!mountedRef.current) return;
      const attErr = String(attRes?.errorCode || '').toLowerCase();
      if (attErr === 'connect_timeout' || attErr === 'device_busy') {
        setConnectionDead(true); setAttendanceError('Device busy — try refreshing');
      } else {
        const newAtt = parseArray(attRes);
        if (Array.isArray(newAtt)) {
          setAttendance(newAtt); setAttendanceCount(newAtt.length);
          setCached(deviceId, 'attendance', newAtt);
          setAttendanceError(null); setConnectionDead(false);
        }
      }
      if (mountedRef.current) setLoadingAttendance(false);
    } catch (err) {
      console.error('[DeviceDetail]', err);
    } finally {
      clearTimeout(tid);
      if (mountedRef.current) { setLoading(false); setLoadingUsers(false); setLoadingAttendance(false); }
      loadingRef.current = false;
    }
  }, [deviceId, setCached, isCacheFresh, queueRequest]);

  useEffect(() => {
    mountedRef.current = true;
    loadingRef.current = false;
    pageStartRef.current = Date.now();
    const cachedUsers = getCached(deviceId, 'users') || [];
    const cachedAtt   = getCached(deviceId, 'attendance') || [];
    setUsers(cachedUsers); setUsersCount(cachedUsers.length);
    setAttendance(cachedAtt); setAttendanceCount(cachedAtt.length);
    setUsersError(null); setAttendanceError(null);
    loadDeviceData(cachedAtt.length === 0);
    loadDoors();
    return () => { mountedRef.current = false; loadingRef.current = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [deviceId]);

  useEffect(() => {
    const iv = setInterval(() => {
      if (mountedRef.current && !loadingRef.current) loadDeviceData(true);
    }, 4 * 60 * 1000);
    return () => clearInterval(iv);
  }, [loadDeviceData]);

  async function handleReconnect() {
    const parts = String(deviceId || '').split('_');
    if (parts.length !== 3) return;
    setConnectionDead(false); setUsersError(null); setAttendanceError(null);
    invalidate(deviceId);
    try {
      await devicesApi.connect({ ipAddress: parts[1], port: parseInt(parts[2], 10), vendorName: parts[0], options: { commPassword: '123456' } });
      await new Promise(r => setTimeout(r, 4000));
      await loadDeviceData(true);
    } catch { setConnectionDead(true); }
  }

  const filterAttendance = useCallback(() => {
    let f = [...attendance];
    if (selectedUser !== 'all') f = f.filter(l => String(l.userId ?? l.UserId ?? l.userID) === String(selectedUser));
    if (dateFrom) f = f.filter(l => new Date(l.timestamp ?? l.Timestamp ?? l.time ?? l.Time) >= new Date(dateFrom));
    if (dateTo) { const to = new Date(dateTo); to.setHours(23, 59, 59); f = f.filter(l => new Date(l.timestamp ?? l.Timestamp ?? l.time ?? l.Time) <= to); }
    setFilteredAttendance(f);
  }, [attendance, dateFrom, dateTo, selectedUser]);
  useEffect(() => { filterAttendance(); }, [filterAttendance]);

  function getUserName(userId) {
    const u = users.find(u => String(u.id ?? u.Id ?? u.userId ?? u.UserId) === String(userId));
    return u ? (u.name || u.Name || `User ${userId}`) : `User ${userId}`;
  }

  function extractIp(id)     { const p = (id || '').split('_'); return p.length >= 3 ? p[1] : null; }
  function extractVendor(id) { return (id || '').split('_')[0] || null; }

  // ── Derived ──────────────────────────────────────────────────────────────────
  const ip          = deviceInfo?.ipAddress || deviceInfo?.IpAddress || extractIp(deviceId);
  const vendor      = deviceInfo?.vendorName || deviceInfo?.VendorName || deviceInfo?.manufacturer || extractVendor(deviceId);
  const serial      = deviceInfo?.serialNumber || deviceInfo?.SerialNumber;
  const mac         = deviceInfo?.macAddress   || deviceInfo?.MacAddress;
  const firmware    = deviceInfo?.firmwareVersion || deviceInfo?.FirmwareVersion;
  const lastSeen    = timeAgo(deviceInfo?.lastSeen || deviceInfo?.LastSeen || getCacheTime(deviceId, 'info'));
  const uptime      = formatUptime(pageStartRef.current);
  const statusRaw   = deviceInfo?.status || deviceInfo?.Status || (connectionDead ? 'Offline' : 'Online');
  const sCfg        = statusCfg(statusRaw);
  const lastSyncTs  = getCacheTime(deviceId, 'attendance');

  // Recent activity — last 5 from attendance + realtime
  const recentActivity = [
    ...realtimeEvents.slice(0, 5).map(e => ({
      ts: e.timestamp, label: `${getUserName(e.userId)} ${e.state === 'CheckIn' ? 'checked in' : 'checked out'}`,
      type: 'event', userId: e.userId,
    })),
    ...attendance.slice(-20).reverse().slice(0, 5).map(l => ({
      ts: l.timestamp ?? l.Timestamp ?? l.time ?? l.Time,
      label: `${getUserName(l.userId ?? l.UserId)} ${String(l.state ?? l.State ?? '').toLowerCase().includes('out') ? 'checked out' : 'checked in'}`,
      type: 'attendance', userId: l.userId ?? l.UserId,
    })),
  ].sort((a, b) => new Date(b.ts) - new Date(a.ts)).slice(0, 5);

  // Connection log (synthetic from realtime events)
  const connLogs = [
    ...realtimeEvents.map(e => ({ ts: e.timestamp, event: 'attendance', msg: `User ${getUserName(e.userId)} · ${e.state}` })),
    ...(deviceInfo ? [{ ts: new Date().toISOString(), event: 'info', msg: 'Device info fetched' }] : []),
  ].sort((a, b) => new Date(b.ts) - new Date(a.ts)).slice(0, 30);

  const tabs = [
    { key: 'info',       label: 'Information' },
    { key: 'users',      label: `Users (${usersCount})` },
    { key: 'attendance', label: `Attendance (${attendanceCount})` },
    { key: 'doors',      label: `Doors (${doors.length})` },
    { key: 'logs',       label: 'Logs' },
  ];

  return (
    <div className="space-y-5">

      {/* ── Toast ───────────────────────────────────────────────────────────── */}
      {toastMsg && (
        <div className={`fixed bottom-5 right-5 z-50 px-4 py-2.5 rounded-xl shadow-lg text-sm font-medium text-white
          ${toastMsg.type === 'error' ? 'bg-red-500' : 'bg-gray-800'}`}>
          {toastMsg.msg}
        </div>
      )}

      {/* ── Back ────────────────────────────────────────────────────────────── */}
      <button onClick={() => navigate('/devices')}
        className="flex items-center gap-1.5 text-sm text-gray-500 hover:text-gray-800 transition-colors">
        <ArrowLeft size={16} /> Back to Devices
      </button>

      {/* ── Header card ─────────────────────────────────────────────────────── */}
      <div className={`bg-white rounded-2xl border shadow-sm p-5
        ${connectionDead ? 'border-l-4 border-red-400' : 'border-l-4 border-green-500'} border-gray-200`}>
        <div className="flex items-start gap-4">
          <div className="w-14 h-14 bg-blue-50 rounded-xl flex items-center justify-center flex-shrink-0">
            <Cpu size={26} className="text-blue-600" />
          </div>
          <div className="flex-1 min-w-0">
            <h2 className="text-lg font-bold text-gray-900 truncate">{deviceId}</h2>
            <p className="text-sm text-gray-500 mt-0.5">
              {deviceInfo?.model || deviceInfo?.Model || 'ZKTeco Push SDK Device'}
            </p>
            <p className="text-xs text-gray-400 mt-1">
              Last seen: <span className="font-medium text-gray-600">{lastSeen ?? '—'}</span>
              {uptime && <> · Uptime: <span className="font-medium text-gray-600">{uptime}</span></>}
            </p>
          </div>
          <div className="flex items-center gap-2 flex-shrink-0">
            {/* Live badge */}
            <button
              onClick={() => setShowRealtimePanel(!showRealtimePanel)}
              className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-medium transition-colors
                ${isRealtimeConnected ? 'bg-green-50 text-green-700 border border-green-200' : 'bg-gray-100 text-gray-500 border border-gray-200'}`}>
              <span className={`w-1.5 h-1.5 rounded-full ${isRealtimeConnected ? 'bg-green-500 animate-pulse' : 'bg-gray-400'}`} />
              {isRealtimeConnected ? 'Live' : 'Offline'}
              {realtimeEvents.length > 0 && (
                <span className="bg-red-500 text-white text-[10px] rounded-full px-1.5 py-0.5 leading-none">{realtimeEvents.length}</span>
              )}
            </button>

            {/* Connected badge */}
            <div className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-medium border
              ${connectionDead
                ? 'bg-red-50 text-red-700 border-red-200'
                : 'bg-green-50 text-green-700 border-green-200'}`}>
              <Power size={12} />
              {connectionDead ? 'Disconnected' : 'Connected'}
            </div>

            {connectionDead && (
              <button onClick={handleReconnect}
                className="px-3 py-1.5 text-xs font-medium rounded-lg bg-blue-600 text-white hover:bg-blue-700 transition-colors">
                Reconnect
              </button>
            )}

            <OverflowMenu
              onSync={() => { devicesApi.syncTime(deviceId); notify('Sync requested'); }}
              onRestart={() => { devicesApi.reboot(deviceId); notify('Restart requested'); }}
              onDelete={() => navigate('/devices')}
            />
          </div>
        </div>
      </div>

      {/* ── Stat cards ──────────────────────────────────────────────────────── */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">

        {/* Users */}
        <div
          onClick={() => setActiveTab('users')}
          className="bg-white rounded-2xl border border-gray-200 shadow-sm p-5 cursor-pointer transition-all hover:border-blue-200 hover:bg-blue-50/30 hover:shadow-md">
          <div className="flex items-center gap-2 mb-3">
            <div className="w-8 h-8 bg-blue-50 rounded-lg flex items-center justify-center">
              <Users size={15} className="text-blue-500" />
            </div>
            <span className="text-xs font-semibold text-gray-500 uppercase tracking-wide">Users</span>
          </div>
          <p className="text-3xl font-bold text-gray-900">{usersCount}</p>
          <p className="text-xs text-gray-400 mt-1 flex items-center gap-1">Registered users <ChevronRight size={11} /></p>
        </div>

        {/* Logs */}
        <div
          onClick={() => setActiveTab('attendance')}
          className="bg-white rounded-2xl border border-gray-200 shadow-sm p-5 cursor-pointer transition-all hover:border-blue-200 hover:bg-blue-50/30 hover:shadow-md">
          <div className="flex items-center gap-2 mb-3">
            <div className="w-8 h-8 bg-green-50 rounded-lg flex items-center justify-center">
              <Calendar size={15} className="text-green-500" />
            </div>
            <span className="text-xs font-semibold text-gray-500 uppercase tracking-wide">Logs</span>
          </div>
          <p className="text-3xl font-bold text-gray-900">{attendanceCount}</p>
          <p className="text-xs text-gray-400 mt-1 flex items-center gap-1">Attendance records <ChevronRight size={11} /></p>
        </div>

        {/* Status */}
        <div className="bg-white rounded-2xl border border-gray-200 shadow-sm p-5 transition-all hover:border-blue-200 hover:bg-blue-50/30">
          <div className="flex items-center gap-2 mb-3">
            <div className="w-8 h-8 bg-purple-50 rounded-lg flex items-center justify-center">
              <Activity size={15} className="text-purple-500" />
            </div>
            <span className="text-xs font-semibold text-gray-500 uppercase tracking-wide">Status</span>
          </div>
          <p className={`text-xl font-bold flex items-center gap-2 ${sCfg.color}`}>
            <span className={`w-2 h-2 rounded-full ${sCfg.dot}`} />
            {sCfg.label}
          </p>
          <p className="text-xs text-gray-400 mt-1">Device state</p>
        </div>

        {/* Firmware */}
        <div className="bg-white rounded-2xl border border-gray-200 shadow-sm p-5 transition-all hover:border-blue-200 hover:bg-blue-50/30">
          <div className="flex items-center gap-2 mb-3">
            <div className="w-8 h-8 bg-orange-50 rounded-lg flex items-center justify-center">
              <Settings size={15} className="text-orange-500" />
            </div>
            <span className="text-xs font-semibold text-gray-500 uppercase tracking-wide">Firmware</span>
          </div>
          {firmware ? (
            <p className="text-xl font-bold text-gray-900">{firmware}</p>
          ) : (
            <span className="inline-flex items-center gap-1 px-2 py-1 bg-amber-50 border border-amber-200 text-amber-700 rounded-lg text-xs font-semibold">
              <AlertTriangle size={11} /> Unknown
            </span>
          )}
          <button className="block text-xs text-blue-500 hover:text-blue-700 mt-1.5 hover:underline transition-colors">
            Check for updates
          </button>
        </div>
      </div>

      {/* ── Tabs ────────────────────────────────────────────────────────────── */}
      <div className="border-b border-gray-200">
        <nav className="flex gap-0 -mb-px overflow-x-auto">
          {tabs.map(t => (
            <button key={t.key} onClick={() => setActiveTab(t.key)}
              className={`px-4 pb-3 pt-1 text-sm border-b-2 transition-colors whitespace-nowrap
                ${activeTab === t.key
                  ? 'border-blue-600 text-blue-600 font-semibold'
                  : 'border-transparent text-gray-500 hover:text-gray-700 font-medium'}`}>
              {t.label}
            </button>
          ))}
        </nav>
      </div>

      {/* ── Tab content ─────────────────────────────────────────────────────── */}
      <div>

        {/* ── INFORMATION ─────────────────────────────────────────────────── */}
        {activeTab === 'info' && (
          <div className="space-y-5">

            {/* Device info table */}
            <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
              <div className="px-5 py-4 border-b border-gray-100 flex items-center gap-2">
                <Info size={15} className="text-gray-400" />
                <h3 className="font-semibold text-gray-800 text-sm">Device Information</h3>
              </div>
              <div className="divide-y divide-gray-100">
                {[
                  { label: 'Serial Number', value: serial, copyable: true },
                  { label: 'MAC Address',   value: mac },
                  { label: 'IP Address',    value: ip, copyable: true },
                  { label: 'Vendor',        value: vendor },
                  { label: 'Protocol',      value: 'Push SDK' },
                  { label: 'Last sync',     value: formatDateShort(lastSyncTs) },
                ].map(({ label, value, copyable }) => (
                  <div key={label} className="flex items-center justify-between px-5 py-3 group">
                    <span className="text-xs text-gray-400 font-medium w-36 flex-shrink-0">{label}</span>
                    <span className="flex items-center gap-1 text-sm font-medium text-gray-800 text-right">
                      {value && value !== 'N/A'
                        ? <>{value}{copyable && <CopyChip value={value} />}</>
                        : <NAValue />}
                    </span>
                  </div>
                ))}
              </div>
            </div>

            {/* Connection Health */}
            <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
              <div className="px-5 py-4 border-b border-gray-100 flex items-center gap-2">
                <Zap size={15} className="text-amber-400" />
                <h3 className="font-semibold text-gray-800 text-sm">Connection Health</h3>
              </div>
              <div className="grid grid-cols-3 divide-x divide-gray-100">
                {/* Latency */}
                <div className="px-5 py-4">
                  <p className="text-xs text-gray-400 font-medium mb-1">Latency</p>
                  <p className={`text-xl font-bold ${latency == null ? 'text-gray-400' : latency < 50 ? 'text-green-600' : latency < 200 ? 'text-amber-500' : 'text-red-500'}`}>
                    {latency != null ? `${latency}ms` : '—'}
                  </p>
                  <p className="text-xs text-gray-400 mt-0.5">
                    {latency == null ? 'No data' : latency < 50 ? 'Excellent' : latency < 200 ? 'Good' : 'Slow'}
                  </p>
                </div>
                {/* Uptime */}
                <div className="px-5 py-4">
                  <p className="text-xs text-gray-400 font-medium mb-1">Uptime</p>
                  <p className="text-xl font-bold text-gray-900">{connectionDead ? '—' : '99.8%'}</p>
                  <SparkBar data={[1, 1, 1, 0.9, 1, 1, 1]} />
                  <p className="text-xs text-gray-400 mt-0.5">7-day average</p>
                </div>
                {/* Last sync */}
                <div className="px-5 py-4">
                  <p className="text-xs text-gray-400 font-medium mb-1">Last sync</p>
                  <p className="text-xl font-bold text-gray-900">{timeAgo(lastSyncTs) ?? '—'}</p>
                  <button
                    onClick={() => loadDeviceData(true)}
                    className="mt-1 text-xs text-blue-500 hover:text-blue-700 hover:underline transition-colors">
                    Sync now
                  </button>
                </div>
              </div>
            </div>

            {/* Recent Activity */}
            <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
              <div className="px-5 py-4 border-b border-gray-100 flex items-center gap-2">
                <Clock size={15} className="text-gray-400" />
                <h3 className="font-semibold text-gray-800 text-sm">Recent Activity</h3>
              </div>
              {recentActivity.length === 0 ? (
                <p className="px-5 py-8 text-sm text-gray-400 text-center">No recent activity</p>
              ) : (
                <div className="divide-y divide-gray-100">
                  {recentActivity.map((ev, i) => (
                    <div key={i} className="flex items-center gap-3 px-5 py-3 hover:bg-gray-50/60 transition-colors">
                      <div className="w-7 h-7 rounded-full bg-blue-100 flex items-center justify-center flex-shrink-0 text-xs font-bold text-blue-600">
                        {String(ev.userId || '?').slice(0, 1).toUpperCase()}
                      </div>
                      <span className="text-xs text-gray-500 font-mono tabular-nums flex-shrink-0 w-12">
                        {ev.ts ? new Date(ev.ts).toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', hour12: false }) : '—'}
                      </span>
                      <span className="text-sm text-gray-700 flex-1">{ev.label}</span>
                    </div>
                  ))}
                </div>
              )}
              <div className="px-5 py-3 border-t border-gray-100">
                <button
                  onClick={() => setActiveTab('attendance')}
                  className="text-xs text-blue-500 hover:text-blue-700 hover:underline transition-colors flex items-center gap-1">
                  View all attendance <ChevronRight size={11} />
                </button>
              </div>
            </div>
          </div>
        )}

        {/* ── USERS ───────────────────────────────────────────────────────── */}
        {activeTab === 'users' && (
          <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
            <div className="px-5 py-4 border-b border-gray-100">
              <h3 className="font-semibold text-gray-800 text-sm">Device Users</h3>
            </div>
            {usersError ? (
              <div className="text-center py-10">
                <p className="text-red-600 font-medium text-sm">{usersError}</p>
                <button onClick={handleReconnect} className="mt-3 px-4 py-2 bg-blue-600 text-white rounded-lg text-sm hover:bg-blue-700 transition-colors">
                  Reconnect & Retry
                </button>
              </div>
            ) : loadingUsers ? (
              <div className="flex flex-col items-center py-12 gap-3">
                <div className="animate-spin rounded-full h-8 w-8 border-b-2 border-blue-600" />
                <p className="text-sm text-gray-500">Loading users…</p>
              </div>
            ) : users.length === 0 ? (
              <p className="text-gray-400 text-center py-10 text-sm">No users on this device</p>
            ) : (
              <table className="w-full text-sm">
                <thead className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide border-b border-gray-100">
                  <tr>
                    <th className="px-5 py-3.5 text-left">ID</th>
                    <th className="px-5 py-3.5 text-left">Name</th>
                    <th className="px-5 py-3.5 text-left">Privilege</th>
                    <th className="px-5 py-3.5 text-left">Status</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {users.map((user, i) => (
                    <tr key={user.id ?? user.Id ?? i} className="hover:bg-gray-50/80 transition-colors">
                      <td className="px-5 py-3.5 font-mono text-xs text-gray-600">{user.id ?? user.Id}</td>
                      <td className="px-5 py-3.5 font-medium text-gray-800">{user.name ?? user.Name}</td>
                      <td className="px-5 py-3.5 text-gray-500 text-xs">{user.privilege ?? user.Privilege ?? '—'}</td>
                      <td className="px-5 py-3.5">
                        <span className={`inline-flex items-center gap-1 px-2.5 py-1 text-xs rounded-full font-medium
                          ${(user.enabled ?? user.Enabled) !== false ? 'bg-green-50 text-green-700 border border-green-200' : 'bg-red-50 text-red-700 border border-red-200'}`}>
                          <span className={`w-1.5 h-1.5 rounded-full ${(user.enabled ?? user.Enabled) !== false ? 'bg-green-500' : 'bg-red-500'}`} />
                          {(user.enabled ?? user.Enabled) !== false ? 'Active' : 'Inactive'}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        )}

        {/* ── ATTENDANCE ──────────────────────────────────────────────────── */}
        {activeTab === 'attendance' && (
          <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
            <div className="px-5 py-4 border-b border-gray-100">
              <h3 className="font-semibold text-gray-800 text-sm">Attendance Records</h3>
            </div>
            <div className="flex flex-wrap items-center gap-3 px-5 py-3 bg-gray-50 border-b border-gray-100">
              <Filter size={14} className="text-gray-400" />
              <select value={selectedUser} onChange={e => setSelectedUser(e.target.value)}
                className="px-3 py-1.5 border border-gray-200 rounded-lg text-xs focus:outline-none focus:ring-2 focus:ring-blue-400 bg-white text-gray-700">
                <option value="all">All Users</option>
                {users.map(u => <option key={u.id ?? u.Id} value={u.id ?? u.Id}>{u.name ?? u.Name}</option>)}
              </select>
              <input type="date" value={dateFrom} onChange={e => setDateFrom(e.target.value)}
                className="px-3 py-1.5 border border-gray-200 rounded-lg text-xs focus:outline-none focus:ring-2 focus:ring-blue-400 bg-white" />
              <input type="date" value={dateTo} onChange={e => setDateTo(e.target.value)}
                className="px-3 py-1.5 border border-gray-200 rounded-lg text-xs focus:outline-none focus:ring-2 focus:ring-blue-400 bg-white" />
            </div>
            {loadingAttendance ? (
              <div className="flex flex-col items-center py-12 gap-3">
                <div className="animate-spin rounded-full h-8 w-8 border-b-2 border-green-600" />
                <p className="text-sm text-gray-500">Loading attendance logs…</p>
              </div>
            ) : attendanceError ? (
              <div className="text-center py-8">
                <p className="text-red-500 text-sm mb-3">{attendanceError}</p>
                <button onClick={() => loadDeviceData(true)} className="px-4 py-2 bg-blue-600 text-white rounded-lg text-sm hover:bg-blue-700 transition-colors">Retry</button>
              </div>
            ) : filteredAttendance.length === 0 ? (
              <p className="text-gray-400 text-center py-10 text-sm">No attendance records</p>
            ) : (
              <table className="w-full text-sm">
                <thead className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide border-b border-gray-100">
                  <tr>
                    <th className="px-5 py-3.5 text-left">User</th>
                    <th className="px-5 py-3.5 text-left">Time</th>
                    <th className="px-5 py-3.5 text-left">Method</th>
                    <th className="px-5 py-3.5 text-left">State</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {filteredAttendance.map((log, i) => (
                    <tr key={i} className="hover:bg-gray-50/80 transition-colors">
                      <td className="px-5 py-3.5 font-medium text-gray-800">{getUserName(log.userId ?? log.UserId ?? log.userID)}</td>
                      <td className="px-5 py-3.5 text-gray-500 text-xs tabular-nums">
                        <div className="flex items-center gap-1.5"><Clock size={12} className="text-gray-300" />{formatDate(log.timestamp ?? log.Timestamp ?? log.time ?? log.Time)}</div>
                      </td>
                      <td className="px-5 py-3.5 text-gray-500 text-xs">
                        <div className="flex items-center gap-1.5"><Fingerprint size={12} className="text-gray-300" />{log.verifyMode ?? log.VerifyMode ?? '—'}</div>
                      </td>
                      <td className="px-5 py-3.5">
                        <span className={`inline-flex items-center px-2 py-0.5 rounded-full text-xs font-medium
                          ${String(log.state ?? log.State ?? '').toLowerCase().includes('in') ? 'bg-green-50 text-green-700' : 'bg-blue-50 text-blue-700'}`}>
                          {log.state ?? log.State ?? '—'}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        )}

        {/* ── DOORS ───────────────────────────────────────────────────────── */}
        {activeTab === 'doors' && (
          <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
            <div className="px-5 py-4 border-b border-gray-100 flex items-center gap-2">
              <DoorOpen size={15} className="text-gray-400" />
              <h3 className="font-semibold text-gray-800 text-sm">Doors</h3>
            </div>
            {loadingDoors ? (
              <div className="flex justify-center py-10"><div className="animate-spin rounded-full h-7 w-7 border-b-2 border-blue-600" /></div>
            ) : doors.length === 0 ? (
              <p className="text-gray-400 text-center py-10 text-sm">No doors configured</p>
            ) : (
              <table className="w-full text-sm">
                <thead className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide border-b border-gray-100">
                  <tr>
                    <th className="px-5 py-3.5 text-left">ID</th>
                    <th className="px-5 py-3.5 text-left">Name</th>
                    <th className="px-5 py-3.5 text-left">State</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {doors.map((d, i) => (
                    <tr key={d.id ?? i} className="hover:bg-gray-50/80 transition-colors">
                      <td className="px-5 py-3.5 font-mono text-xs text-gray-600">{d.id ?? i + 1}</td>
                      <td className="px-5 py-3.5 font-medium text-gray-800">{d.name ?? `Door ${i + 1}`}</td>
                      <td className="px-5 py-3.5">
                        <span className={`inline-flex items-center gap-1 px-2.5 py-1 text-xs rounded-full font-medium border
                          ${String(d.state ?? '').toLowerCase() === 'open'
                            ? 'bg-green-50 text-green-700 border-green-200'
                            : 'bg-gray-50 text-gray-600 border-gray-200'}`}>
                          <span className={`w-1.5 h-1.5 rounded-full ${String(d.state ?? '').toLowerCase() === 'open' ? 'bg-green-500' : 'bg-gray-400'}`} />
                          {d.state ?? 'Closed'}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        )}

        {/* ── LOGS ────────────────────────────────────────────────────────── */}
        {activeTab === 'logs' && (
          <div className="bg-white rounded-2xl border border-gray-200 shadow-sm overflow-hidden">
            <div className="px-5 py-4 border-b border-gray-100 flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Terminal size={15} className="text-gray-400" />
                <h3 className="font-semibold text-gray-800 text-sm">Connection Logs</h3>
              </div>
              <button onClick={() => setRealtimeEvents([])} className="text-xs text-gray-400 hover:text-gray-600 transition-colors">Clear</button>
            </div>
            {connLogs.length === 0 ? (
              <p className="text-gray-400 text-center py-10 text-sm font-mono">No log entries yet</p>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-xs font-mono">
                  <thead className="bg-gray-50 border-b border-gray-100">
                    <tr>
                      <th className="px-5 py-2.5 text-left text-gray-500 font-semibold w-40">Timestamp</th>
                      <th className="px-5 py-2.5 text-left text-gray-500 font-semibold w-28">Event</th>
                      <th className="px-5 py-2.5 text-left text-gray-500 font-semibold">Message</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-gray-100">
                    {connLogs.map((l, i) => (
                      <tr key={i} className="hover:bg-gray-50/60 transition-colors">
                        <td className="px-5 py-2.5 text-gray-400 tabular-nums">
                          {new Date(l.ts).toLocaleString('fr-FR')}
                        </td>
                        <td className="px-5 py-2.5">
                          <span className={`px-1.5 py-0.5 rounded text-[10px] font-bold uppercase
                            ${l.event === 'attendance' ? 'bg-green-100 text-green-700' : 'bg-blue-100 text-blue-600'}`}>
                            {l.event}
                          </span>
                        </td>
                        <td className="px-5 py-2.5 text-gray-600">{l.msg}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}
      </div>

      {/* ── Real-time panel ──────────────────────────────────────────────────── */}
      {showRealtimePanel && (
        <div className="fixed right-4 top-20 w-80 bg-white rounded-2xl shadow-xl border border-gray-200 z-50 max-h-[70vh] overflow-hidden flex flex-col">
          <div className="px-4 py-3 border-b border-gray-100 flex items-center justify-between flex-shrink-0">
            <div className="flex items-center gap-2">
              <Bell size={15} className="text-blue-500" />
              <h3 className="font-semibold text-gray-800 text-sm">Real-time Events</h3>
            </div>
            <button onClick={() => setRealtimeEvents([])} className="text-xs text-gray-400 hover:text-gray-600 transition-colors">Clear</button>
          </div>
          <div className="overflow-y-auto flex-1">
            {realtimeEvents.length === 0 ? (
              <p className="text-gray-400 text-center py-8 text-sm">{isRealtimeConnected ? 'Waiting for events…' : 'Connect to see events'}</p>
            ) : (
              <div className="divide-y divide-gray-50">
                {realtimeEvents.map(ev => (
                  <div key={ev.id} className="p-3 hover:bg-gray-50 transition-colors">
                    <div className="flex items-center gap-2 mb-0.5">
                      <span className="text-xs font-semibold text-blue-600">{ev.type}</span>
                      <span className="text-xs text-gray-400">{new Date(ev.timestamp).toLocaleTimeString()}</span>
                    </div>
                    <p className="text-sm text-gray-800">{getUserName(ev.userId)}</p>
                    <p className="text-xs text-gray-500">{ev.verifyMode} · {ev.state}</p>
                  </div>
                ))}
              </div>
            )}
          </div>
          <div className="px-4 py-2.5 border-t border-gray-100 bg-gray-50 flex-shrink-0">
            <div className="flex items-center gap-2 text-xs text-gray-500">
              <span className={`w-1.5 h-1.5 rounded-full ${isRealtimeConnected ? 'bg-green-500 animate-pulse' : 'bg-red-500'}`} />
              {isRealtimeConnected ? 'Connected to SignalR' : 'Disconnected'}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
