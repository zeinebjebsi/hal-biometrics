import { useEffect, useState, useRef } from 'react';
import { AreaChart, Area, BarChart, Bar, XAxis, YAxis, Tooltip, ResponsiveContainer } from 'recharts';
import { Cpu, Users, Calendar, Activity, Clock, Wifi, RefreshCw } from 'lucide-react';
import { devicesApi, healthApi, cacheApi, usersApi } from '../services/api';
import { StatCard, Card, CardHeader, Badge, Spinner } from '../components/ui';
import DoorsLiveWidget from '../components/DoorsLiveWidget';

const MOCK_ATTENDANCE = [
  { day: 'Mon', count: 24 },
  { day: 'Tue', count: 38 },
  { day: 'Wed', count: 31 },
  { day: 'Thu', count: 45 },
  { day: 'Fri', count: 52 },
  { day: 'Sat', count: 18 },
  { day: 'Sun', count: 9  },
];

export default function Dashboard() {
  const [loading, setLoading]   = useState(true);
  const [devices, setDevices]   = useState([]);
  const [vendors, setVendors]   = useState([]);
  const [health, setHealth]     = useState(null);
  const [attendanceData, setAttendanceData] = useState([]);
  const [totalUsers, setTotalUsers] = useState(0);
  const [todayLogs, setTodayLogs] = useState(0);
  const [lastRefresh, setLastRefresh] = useState(new Date());
  const mountedRef = useRef(true);
  useEffect(() => { mountedRef.current = true; return () => { mountedRef.current = false; }; }, []);

  async function load() {
    // Don't set loading=true on re-fetches — only the initial useState(true) triggers the spinner
    try {
      const [dRes, vRes, hRes] = await Promise.all([
        devicesApi.getAll(),
        devicesApi.getVendors(),
        healthApi.getAll(),
      ]);
      if (!mountedRef.current) return;
      if (dRes?.success) setDevices(dRes.data || []);
      if (vRes?.success) setVendors(vRes.data || []);
      if (hRes?.success) setHealth(hRes.data);

      // Load attendance data in background (don't block UI)
      loadAttendanceData(dRes?.data || []);
    } catch (e) {
      console.error('Dashboard load error:', e);
    } finally {
      if (mountedRef.current) {
        setLoading(false);
        setLastRefresh(new Date());
      }
    }
  }

  async function loadAttendanceData(devicesList) {
    // Don't block UI - load in background
    let allLogs = [];

    // ── Phase 1: instant cache read for all devices ────────────────────────────
    // deviceUserCounts tracks per-device counts so Phase 2 can update in place.
    const deviceUserCounts = {};

    const cacheResults = await Promise.allSettled(
      devicesList.map(async (device) => {
        const deviceId = device.deviceId || device.DeviceId;
        try {
          const [attRes, cacheRes] = await Promise.all([
            cacheApi.getLogs(deviceId),
            cacheApi.getUsers(deviceId),
          ]);
          const logs = attRes?.data?.Logs || attRes?.data?.logs || (Array.isArray(attRes?.data) ? attRes.data : []);
          const usersArr = cacheRes?.data?.Users || cacheRes?.data?.users || (Array.isArray(cacheRes?.data) ? cacheRes.data : []);
          return { deviceId, logs, userCount: usersArr.length, cacheHit: usersArr.length > 0 };
        } catch (e) {
          return { deviceId: device.deviceId || device.DeviceId, logs: [], userCount: 0, cacheHit: false };
        }
      })
    );

    const coldDevices = [];
    cacheResults.forEach(result => {
      if (result.status === 'fulfilled') {
        const { deviceId, logs, userCount, cacheHit } = result.value;
        allLogs = [...allLogs, ...logs];
        deviceUserCounts[deviceId] = userCount;
        if (!cacheHit) coldDevices.push(deviceId);
      }
    });

    // Show cached totals immediately
    if (mountedRef.current) setTotalUsers(Object.values(deviceUserCounts).reduce((a, b) => a + b, 0));

    // ── Phase 2: background live count for cold-cache devices ─────────────────
    if (coldDevices.length > 0) {
      coldDevices.forEach(async (deviceId) => {
        try {
          const countRes = await usersApi.getCount(deviceId);
          const liveCount = typeof countRes?.data === 'number' ? countRes.data : 0;
          if (liveCount > 0 && mountedRef.current) {
            deviceUserCounts[deviceId] = liveCount;
            setTotalUsers(Object.values(deviceUserCounts).reduce((a, b) => a + b, 0));
          }
        } catch (_) { /* ignore – device may be offline */ }
      });
    }
    
    // Count today's logs
    const getTs = (log) => log.timestamp || log.Timestamp || log.time || log.Time || '';
    const today = new Date().toDateString();
    const todayCount = allLogs.filter(log =>
      new Date(getTs(log)).toDateString() === today
    ).length;
    if (mountedRef.current) setTodayLogs(todayCount);

    // Aggregate by day of week
    const dayNames = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
    const dayCounts = {};

    dayNames.forEach(day => dayCounts[day] = 0);

    const now = new Date();
    const weekStart = new Date(now);
    weekStart.setDate(now.getDate() - now.getDay());
    weekStart.setHours(0, 0, 0, 0);

    allLogs.forEach(log => {
      const logDate = new Date(getTs(log));
      if (logDate >= weekStart) {
        const dayName = dayNames[logDate.getDay()];
        dayCounts[dayName]++;
      }
    });
    
    const chartData = [
      { day: 'Mon', count: dayCounts['Mon'] },
      { day: 'Tue', count: dayCounts['Tue'] },
      { day: 'Wed', count: dayCounts['Wed'] },
      { day: 'Thu', count: dayCounts['Thu'] },
      { day: 'Fri', count: dayCounts['Fri'] },
      { day: 'Sat', count: dayCounts['Sat'] },
      { day: 'Sun', count: dayCounts['Sun'] },
    ];
    
    if (mountedRef.current) setAttendanceData(chartData);
  }

  useEffect(() => { 
    load(); 
  }, []);

  if (loading && devices.length === 0) return <Spinner />;

  const connected = devices.filter(d => (d.status || d.Status) === 'Connected').length;
  const healthStatus = health?.status || (connected > 0 ? 'Healthy' : 'Warning');

  // Per-vendor bar data
  const vendorData = vendors.map(v => ({
    name: v,
    devices: devices.filter(d => (d.vendorName || d.VendorName) === v).length,
  }));

  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="flex items-center justify-between">
        <div>
          <h2 className="text-2xl font-bold text-gray-900">Dashboard</h2>
          <p className="text-sm text-gray-400 mt-0.5">
            Last updated {lastRefresh.toLocaleTimeString()}
          </p>
        </div>
        <button onClick={load} className="flex items-center gap-2 px-3 py-2 text-sm text-gray-500 hover:bg-gray-100 rounded-lg transition">
          <RefreshCw size={15} /> Refresh
        </button>
      </div>

      {/* Stats */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <StatCard title="Total Devices"  value={devices.length} icon={Cpu}           color="bg-blue-500"   sub={`${vendors.length} vendors`} />
        <StatCard title="Connected"      value={connected}      icon={Wifi}          color="bg-blue-500"  sub="Currently online" />
        <StatCard title="Total Users"    value={totalUsers}     icon={Users}         color="bg-blue-500" sub="Across all devices" />
        <StatCard title="Today's Logs"   value={todayLogs}      icon={Calendar}      color="bg-blue-500"  sub="Attendance records" />
      </div>

      {/* Charts row */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        {/* Attendance area chart */}
        <Card className="lg:col-span-2">
          <CardHeader title="Attendance This Week" />
          <div className="px-4 py-4 h-52">
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={attendanceData.length > 0 ? attendanceData : MOCK_ATTENDANCE}>
                <defs>
                  <linearGradient id="aGrad" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="5%"  stopColor="#3b82f6" stopOpacity={0.2} />
                    <stop offset="95%" stopColor="#3b82f6" stopOpacity={0} />
                  </linearGradient>
                </defs>
                <XAxis dataKey="day" tick={{ fontSize: 11 }} axisLine={false} tickLine={false} />
                <YAxis tick={{ fontSize: 11 }} axisLine={false} tickLine={false} allowDecimals={false} />
                <Tooltip contentStyle={{ fontSize: 12, borderRadius: 8, border: 'none', boxShadow: '0 4px 20px rgba(0,0,0,.1)' }} />
                <Area type="monotone" dataKey="count" stroke="#3b82f6" strokeWidth={2} fill="url(#aGrad)" />
              </AreaChart>
            </ResponsiveContainer>
          </div>
        </Card>

        {/* Devices by vendor */}
        <Card>
          <CardHeader title="Devices by Vendor" />
          <div className="px-4 py-4 h-52">
            {vendorData.length > 0 ? (
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={vendorData} layout="vertical">
                  <XAxis type="number" tick={{ fontSize: 11 }} axisLine={false} tickLine={false} allowDecimals={false} />
                  <YAxis type="category" dataKey="name" tick={{ fontSize: 11 }} axisLine={false} tickLine={false} width={80} />
                  <Tooltip contentStyle={{ fontSize: 12, borderRadius: 8 }} />
                  <Bar dataKey="devices" fill="#6366f1" radius={[0, 4, 4, 0]} />
                </BarChart>
              </ResponsiveContainer>
            ) : (
              <div className="flex items-center justify-center h-full text-gray-400 text-sm">No devices yet</div>
            )}
          </div>
        </Card>
      </div>

      {/* Bottom row */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        {/* Connected devices */}
        <Card className="lg:col-span-2">
          <CardHeader title="Connected Devices">
            <span className="text-xs text-gray-400">{devices.length} total</span>
          </CardHeader>
          <div className="divide-y divide-gray-50">
            {devices.length === 0 ? (
              <div className="px-6 py-8 text-center text-sm text-gray-400">No devices connected</div>
            ) : devices.slice(0, 6).map((d, i) => {
              const id     = d.deviceId || d.DeviceId || `device-${i}`;
              const ip     = d.ipAddress || d.IpAddress;
              const vendor = d.vendorName || d.VendorName;
              const status = d.status || d.Status;
              return (
                <div key={id} className="flex items-center gap-3 px-6 py-3">
                  <div className="w-8 h-8 bg-blue-50 rounded-lg flex items-center justify-center">
                    <Cpu size={15} className="text-blue-600" />
                  </div>
                  <div className="flex-1 min-w-0">
                    <p className="text-sm font-medium text-gray-800 truncate">{id}</p>
                    <p className="text-xs text-gray-400 truncate">{ip} · {vendor}</p>
                  </div>
                  <Badge status={status} />
                </div>
              );
            })}
          </div>
        </Card>

        {/* System status */}
        <Card>
          <CardHeader title="System Status" />
          <div className="px-5 py-4 space-y-3">
            <StatusRow icon={Activity} label="HAL Service"     status="Running"   color="text-green-600" />
            <StatusRow icon={Wifi}     label="API"             status="Online"    color="text-green-600" />
            <StatusRow icon={Cpu}      label="Devices"         status={connected > 0 ? `${connected} online` : 'None'} color={connected > 0 ? 'text-green-600' : 'text-amber-500'} />
            <StatusRow icon={Clock}    label="Health Monitor"  status={health ? 'Active' : 'Inactive'} color={health ? 'text-green-600' : 'text-gray-400'} />
            <div className="pt-2 border-t mt-2">
              <div className="flex items-center justify-between">
                <span className="text-xs text-gray-500 font-medium">Overall Health</span>
                <Badge status={healthStatus} />
              </div>
            </div>
          </div>
        </Card>
      </div>

      {/* Doors live widget */}
      <DoorsLiveWidget />
    </div>
  );
}

function StatusRow({ icon: Icon, label, status, color }) {
  return (
    <div className="flex items-center justify-between">
      <div className="flex items-center gap-2 text-sm text-gray-600">
        <Icon size={15} className={color} />
        {label}
      </div>
      <span className={`text-xs font-medium ${color}`}>{status}</span>
    </div>
  );
}
