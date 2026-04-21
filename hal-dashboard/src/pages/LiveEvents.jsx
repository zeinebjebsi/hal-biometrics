import { useEffect, useState, useRef, useCallback, useMemo } from 'react';
import { Radio, Square, Wifi, WifiOff, Copy, Check, ChevronDown, ChevronRight, Search, X, Pause, Play } from 'lucide-react';
import { devicesApi, eventsApi } from '../services/api';
import { Btn, Card, Select } from '../components/ui';
import { useToast } from '../hooks/useToast';

// ── Event type config ─────────────────────────────────────────────────────────
const EVENT_TYPES = {
  attendance:  { label: 'Attendance',  bg: 'bg-blue-100',   text: 'text-blue-700',   dot: 'bg-blue-500' },
  access:      { label: 'Access',      bg: 'bg-green-100',  text: 'text-green-700',  dot: 'bg-green-500' },
  door:        { label: 'Door',        bg: 'bg-amber-100',  text: 'text-amber-700',  dot: 'bg-amber-500' },
  alarm:       { label: 'Alarm',       bg: 'bg-red-100',    text: 'text-red-700',    dot: 'bg-red-500' },
  connection:  { label: 'Connection',  bg: 'bg-purple-100', text: 'text-purple-700', dot: 'bg-purple-500' },
};
function typeConf(t) { return EVENT_TYPES[String(t || '').toLowerCase()] || { label: t || 'Event', bg: 'bg-gray-100', text: 'text-gray-600', dot: 'bg-gray-400' }; }

// ── Status pill with animation ────────────────────────────────────────────────
function StatusPill({ status }) {
  const s = String(status || '').toLowerCase();
  const isRunning = s === 'running';
  const isError   = s === 'error' || s === 'failed';

  if (isRunning) return (
    <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold bg-green-50 text-green-700 border border-green-200">
      <span className="relative flex h-2 w-2">
        <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-green-400 opacity-75" />
        <span className="relative inline-flex rounded-full h-2 w-2 bg-green-500" />
      </span>
      Connected
    </span>
  );
  if (isError) return (
    <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold bg-red-50 text-red-700 border border-red-200 animate-pulse">
      <span className="w-2 h-2 rounded-full bg-red-500" />
      Error
    </span>
  );
  return (
    <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold bg-gray-100 text-gray-500 border border-gray-200">
      <span className="w-2 h-2 rounded-full bg-gray-400" />
      Stopped
    </span>
  );
}

// ── Event type badge ──────────────────────────────────────────────────────────
function TypeBadge({ type }) {
  const c = typeConf(type);
  return (
    <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded text-xs font-semibold ${c.bg} ${c.text} shrink-0`}>
      <span className={`w-1.5 h-1.5 rounded-full ${c.dot}`} />
      {c.label}
    </span>
  );
}

// ── Copy button ───────────────────────────────────────────────────────────────
function CopyBtn({ text, className = '' }) {
  const [copied, setCopied] = useState(false);
  function copy(e) {
    e.stopPropagation();
    navigator.clipboard.writeText(text).then(() => { setCopied(true); setTimeout(() => setCopied(false), 1500); });
  }
  return (
    <button onClick={copy} title={copied ? 'Copied!' : 'Copy'} className={`transition-colors ${className}`}>
      {copied ? <Check size={12} className="text-green-500" /> : <Copy size={12} />}
    </button>
  );
}

// ── Live timer ────────────────────────────────────────────────────────────────
function LiveTimer({ startedAt }) {
  const [elapsed, setElapsed] = useState(0);
  useEffect(() => {
    if (!startedAt) return;
    const tick = () => setElapsed(Math.floor((Date.now() - startedAt) / 1000));
    tick();
    const id = setInterval(tick, 1000);
    return () => clearInterval(id);
  }, [startedAt]);
  const h = String(Math.floor(elapsed / 3600)).padStart(2, '0');
  const m = String(Math.floor((elapsed % 3600) / 60)).padStart(2, '0');
  const s = String(elapsed % 60).padStart(2, '0');
  return <span className="font-mono">{h}:{m}:{s}</span>;
}

// ── Single event row ──────────────────────────────────────────────────────────
function EventRow({ evt }) {
  const [open, setOpen] = useState(false);
  const type = evt.type || evt.eventType || 'event';
  const data = evt.data || {};
  const userId = data.userId || data.UserId || evt.userId || '—';
  const device = evt.deviceId || evt.DeviceId || '—';

  return (
    <div className="border-b border-gray-800 last:border-0">
      <button
        className="w-full flex items-center gap-3 px-3 py-2 hover:bg-gray-800/60 transition-colors text-left"
        onClick={() => setOpen(o => !o)}>
        {/* timestamp */}
        <span className="text-gray-500 font-mono text-xs shrink-0 w-20 tabular-nums">{evt.time}</span>
        {/* type badge */}
        <TypeBadge type={type} />
        {/* user */}
        <span className="text-gray-300 text-xs font-mono flex-1 truncate">
          {userId !== '—' ? <span className="text-green-400">uid:</span> : null}{userId}
        </span>
        {/* device */}
        <span className="text-gray-600 text-xs truncate max-w-[120px] hidden sm:block">{device}</span>
        {/* expand chevron */}
        {open
          ? <ChevronDown size={12} className="text-gray-500 shrink-0" />
          : <ChevronRight size={12} className="text-gray-500 shrink-0" />}
      </button>
      {open && (
        <div className="px-3 pb-3 bg-gray-950/60">
          <pre className="text-xs text-green-300 font-mono whitespace-pre-wrap break-all leading-relaxed pt-2">
            {JSON.stringify(evt, null, 2)}
          </pre>
        </div>
      )}
    </div>
  );
}

// ── Main page ─────────────────────────────────────────────────────────────────
export default function LiveEvents() {
  const [devices, setDevices] = useState([]);
  const [selected, setSelected] = useState('');
  const [events, setEvents] = useState([]);
  const [isRunning, setIsRunning] = useState(false);
  const [status, setStatus] = useState('Stopped');
  const toastApi = useToast();
  const [pauseScroll, setPauseScroll] = useState(false);
  const [search, setSearch] = useState('');
  const [typeFilter, setTypeFilter] = useState('');
  const [startedAt, setStartedAt] = useState(null);

  const connRef  = useRef(null);
  const streamRef = useRef(null);
  const eventsRef = useRef(events);
  eventsRef.current = events;

  const notify = (m, t = 'success') => {
    if (t === 'error') toastApi.error(m);
    else if (t === 'warning') toastApi.warning(m);
    else toastApi.success(m);
  };

  // ── Load devices ─────────────────────────────────────────────────────────
  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (r?.success) {
        setDevices(r.data || []);
        if (!selected && r.data?.length) setSelected(r.data[0].deviceId || r.data[0].DeviceId);
      }
    });
  }, [selected]);

  // ── Fetch initial status ──────────────────────────────────────────────────
  const fetchStatus = useCallback(async () => {
    if (!selected) return;
    try {
      const r = await eventsApi.getStatus(selected);
      if (r?.success) {
        const nextStatus = r.data?.status || 'Stopped';
        setStatus(nextStatus);
        const running = String(nextStatus).toLowerCase() === 'running';
        setIsRunning(running);
        if (running) initSignalR();
      }
    } catch {}
  }, [selected]);

  useEffect(() => { fetchStatus(); }, [fetchStatus]);

  // ── Cleanup on unmount ────────────────────────────────────────────────────
  useEffect(() => {
    return () => { if (connRef.current) connRef.current.connection.stop(); };
  }, []);

  // ── Auto-scroll ───────────────────────────────────────────────────────────
  useEffect(() => {
    if (!pauseScroll && streamRef.current) {
      streamRef.current.scrollTop = streamRef.current.scrollHeight;
    }
  }, [events, pauseScroll]);

  // ── SignalR ───────────────────────────────────────────────────────────────
  function initSignalR() {
    if (connRef.current) return;
    if (!window.$ || !window.$.hubConnection) {
      console.warn('[LiveEvents] SignalR not available');
      return;
    }
    const $ = window.$;
    const connection = $.hubConnection('http://localhost:8080/signalr');
    const proxy = connection.createHubProxy('deviceEvents');

    proxy.on('onEvent', (evt) => {
      setEvents(prev => [...prev, { id: Date.now(), time: new Date().toLocaleTimeString('en-US', { hour12: false }), ...evt }].slice(-500));
    });

    connection.start()
      .done(() => { console.log('[LiveEvents] SignalR connected'); })
      .fail((err) => { console.error('[LiveEvents] SignalR error:', err); setStatus('Error'); });

    connRef.current = { connection, proxy };
  }

  // ── Start / Stop ──────────────────────────────────────────────────────────
  async function start() {
    if (!selected) return;
    try {
      const r = await eventsApi.start(selected);
      if (r?.success) {
        setIsRunning(true); setStatus('Running'); setStartedAt(Date.now()); notify('Listener started');
        initSignalR();
      } else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  async function stop() {
    if (!selected) return;
    try {
      const r = await eventsApi.stop(selected);
      if (r?.success) {
        setIsRunning(false); setStatus('Stopped'); setStartedAt(null); notify('Listener stopped');
        if (connRef.current) { connRef.current.connection.stop(); connRef.current = null; }
      } else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  // ── Counters per type ─────────────────────────────────────────────────────
  const counters = useMemo(() => {
    const map = {};
    events.forEach(e => {
      const t = String(e.type || e.eventType || 'event').toLowerCase();
      map[t] = (map[t] || 0) + 1;
    });
    return map;
  }, [events]);

  // ── Events/min ────────────────────────────────────────────────────────────
  const eventsPerMin = useMemo(() => {
    if (!startedAt || events.length === 0) return 0;
    const mins = Math.max((Date.now() - startedAt) / 60000, 0.016);
    return (events.length / mins).toFixed(1);
  }, [events, startedAt]);

  // ── Filtered events ───────────────────────────────────────────────────────
  const filtered = useMemo(() => {
    let r = events;
    if (typeFilter) r = r.filter(e => String(e.type || e.eventType || '').toLowerCase() === typeFilter);
    if (search.trim()) {
      const q = search.trim().toLowerCase();
      r = r.filter(e => JSON.stringify(e).toLowerCase().includes(q));
    }
    return r;
  }, [events, typeFilter, search]);

  const hubUrl = '/hub/events';

  return (
    <div className="space-y-4">

      {/* ── Header ────────────────────────────────────────────────────────── */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-gray-900">Live Events</h1>
          <p className="text-sm text-gray-500">Real-time device event stream</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Select value={selected} onChange={e => { setSelected(e.target.value); setEvents([]); }} className="text-sm">
            <option value="">Select device…</option>
            {devices.map(d => {
              const id = d.deviceId || d.DeviceId;
              return <option key={id} value={id}>{id}</option>;
            })}
          </Select>
          <StatusPill status={status} />
          {isRunning
            ? <Btn variant="danger" icon={Square} onClick={stop}>Stop</Btn>
            : <Btn icon={Radio} onClick={start} disabled={!selected}>Start</Btn>}
        </div>
      </div>

      {/* ── Main layout ───────────────────────────────────────────────────── */}
      <div className="grid grid-cols-1 lg:grid-cols-4 gap-4">

        {/* ── Left: terminal stream (3 cols) ─────────────────────────────── */}
        <div className="lg:col-span-3 flex flex-col gap-3">

          {/* Counter chips */}
          {events.length > 0 && (
            <div className="flex flex-wrap items-center gap-2">
              {Object.entries(counters).map(([type, count]) => {
                const c = typeConf(type);
                const active = typeFilter === type;
                return (
                  <button key={type}
                    onClick={() => setTypeFilter(active ? '' : type)}
                    className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold border transition-colors ${
                      active ? `${c.bg} ${c.text} border-current` : 'bg-white text-gray-600 border-gray-200 hover:border-gray-300'
                    }`}>
                    <span className={`w-1.5 h-1.5 rounded-full ${c.dot}`} />
                    {c.label}: <span className="font-bold">{count}</span>
                  </button>
                );
              })}
              {typeFilter && (
                <button onClick={() => setTypeFilter('')} className="text-xs text-gray-400 hover:text-gray-600 underline">
                  Show all
                </button>
              )}
            </div>
          )}

          {/* Search + controls bar */}
          <div className="flex items-center gap-2">
            <div className="relative flex-1">
              <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-gray-400 pointer-events-none" />
              <input
                type="text"
                value={search}
                onChange={e => setSearch(e.target.value)}
                placeholder="Search events…"
                className="w-full pl-8 pr-8 py-1.5 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-400"
              />
              {search && (
                <button onClick={() => setSearch('')} className="absolute right-2.5 top-1/2 -translate-y-1/2 text-gray-400 hover:text-gray-600">
                  <X size={12} />
                </button>
              )}
            </div>
            <button
              onClick={() => setPauseScroll(p => !p)}
              title={pauseScroll ? 'Resume auto-scroll' : 'Pause auto-scroll'}
              className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg border text-xs font-medium transition-colors ${
                pauseScroll
                  ? 'bg-amber-50 text-amber-700 border-amber-200'
                  : 'bg-white text-gray-500 border-gray-200 hover:border-gray-300'
              }`}>
              {pauseScroll ? <><Pause size={12} /> Paused</> : <><Play size={12} /> Auto-scroll</>}
            </button>
            {events.length > 0 && (
              <button
                onClick={() => setEvents([])}
                className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-gray-200 text-xs font-medium text-gray-500 hover:text-red-600 hover:border-red-200 bg-white transition-colors">
                <X size={12} /> Clear
              </button>
            )}
          </div>

          {/* Terminal */}
          <div className="bg-gray-900 rounded-xl border border-gray-800 flex flex-col overflow-hidden">
            {/* Terminal title bar */}
            <div className="flex items-center justify-between px-4 py-2.5 border-b border-gray-800 bg-gray-950/60">
              <div className="flex items-center gap-2">
                <span className="w-2.5 h-2.5 rounded-full bg-red-500/70" />
                <span className="w-2.5 h-2.5 rounded-full bg-amber-400/70" />
                <span className="w-2.5 h-2.5 rounded-full bg-green-500/70" />
                <span className="ml-2 text-xs text-gray-500 font-mono">event-stream — {selected || 'no device'}</span>
              </div>
              <span className="text-xs text-gray-600 font-mono">{filtered.length} events</span>
            </div>

            {/* Stream body */}
            <div ref={streamRef} className="h-[420px] overflow-y-auto font-mono text-xs">
              {filtered.length === 0 ? (
                <div className="flex flex-col items-center justify-center h-full text-center px-6">
                  {!isRunning ? (
                    <>
                      <div className="w-14 h-14 rounded-2xl bg-gray-800 flex items-center justify-center mb-4">
                        <Radio size={24} className="text-gray-600" />
                      </div>
                      <p className="text-gray-400 font-semibold text-sm mb-1">Listener is stopped</p>
                      <p className="text-gray-600 text-xs">Press Start to begin receiving real-time events from this device</p>
                    </>
                  ) : (
                    <>
                      <div className="w-14 h-14 rounded-2xl bg-gray-800 flex items-center justify-center mb-4">
                        <span className="relative flex h-4 w-4">
                          <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-green-400 opacity-50" />
                          <span className="relative inline-flex rounded-full h-4 w-4 bg-green-500/30 border border-green-500" />
                        </span>
                      </div>
                      <p className="text-gray-400 font-semibold text-sm mb-1">Listening…</p>
                      <p className="text-gray-600 text-xs">Waiting for events from {selected}</p>
                    </>
                  )}
                </div>
              ) : (
                filtered.map(evt => <EventRow key={evt.id} evt={evt} />)
              )}
            </div>
          </div>
        </div>

        {/* ── Right: connection info ─────────────────────────────────────── */}
        <div className="flex flex-col gap-3">
          <Card>
            <div className="px-4 py-3 border-b border-gray-100 flex items-center justify-between">
              <h3 className="font-semibold text-gray-800 text-sm">Connection Info</h3>
              {isRunning ? <Wifi size={14} className="text-green-500" /> : <WifiOff size={14} className="text-gray-400" />}
            </div>

            <div className="px-4 py-3 space-y-3">
              {/* Hub URL */}
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs text-gray-500">Hub URL</span>
                <span className="flex items-center gap-1.5 font-mono text-xs text-gray-700 bg-gray-100 px-2 py-0.5 rounded">
                  {hubUrl}
                  <CopyBtn text={hubUrl} className="text-gray-400 hover:text-blue-600" />
                </span>
              </div>

              {/* Device */}
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs text-gray-500">Device</span>
                <span className="text-xs text-gray-700 truncate max-w-[130px] text-right">{selected || '—'}</span>
              </div>

              {/* Status */}
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs text-gray-500">Status</span>
                <StatusPill status={status} />
              </div>

              {/* Connected for */}
              {isRunning && startedAt && (
                <div className="flex items-center justify-between gap-2">
                  <span className="text-xs text-gray-500">Connected for</span>
                  <span className="text-xs text-green-600 font-medium"><LiveTimer startedAt={startedAt} /></span>
                </div>
              )}

              {/* Events/min */}
              {isRunning && (
                <div className="flex items-center justify-between gap-2">
                  <span className="text-xs text-gray-500">Events/min</span>
                  <span className="text-xs text-gray-700 font-mono font-semibold">{eventsPerMin}</span>
                </div>
              )}

              {/* Total buffered */}
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs text-gray-500">Buffered</span>
                <span className="text-xs text-gray-700 font-mono">{events.length} / 500</span>
              </div>
            </div>

            {!isRunning && (
              <div className="px-4 pb-4">
                <p className="text-xs text-gray-400">SignalR connection for real-time events. Press Start to listen.</p>
              </div>
            )}
          </Card>

          {/* Type legend */}
          <Card>
            <div className="px-4 py-3 border-b border-gray-100">
              <h3 className="font-semibold text-gray-800 text-sm">Event Types</h3>
            </div>
            <div className="px-4 py-3 space-y-2">
              {Object.entries(EVENT_TYPES).map(([key, c]) => (
                <div key={key} className="flex items-center justify-between">
                  <span className={`inline-flex items-center gap-1.5 text-xs font-medium ${c.text}`}>
                    <span className={`w-2 h-2 rounded-full ${c.dot}`} /> {c.label}
                  </span>
                  <span className="text-xs font-mono text-gray-500">{counters[key] ?? 0}</span>
                </div>
              ))}
            </div>
          </Card>
        </div>
      </div>

    </div>
  );
}
