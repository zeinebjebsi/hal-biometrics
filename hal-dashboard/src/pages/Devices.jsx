import { useEffect, useState, useCallback, useRef } from 'react';
import { useNavigate } from 'react-router-dom';
import { Cpu, Plus, RefreshCw, PowerOff, Clock, RotateCcw, Info, Unplug } from 'lucide-react';
import { devicesApi } from '../services/api';
import { useDeviceCache } from '../context/DeviceContext';
import { PageHeader, Badge, Btn, Card, Modal, Input, Select, Toast, EmptyState, Table, Spinner } from '../components/ui';

const EMPTY_FORM = {
  vendorName: 'Hikvision', ipAddress: '', port: 80,
  options: { username: 'admin', password: '', useNativeSdk: true, commPassword: '' }
};

// Vendor-specific default ports and options
const VENDOR_DEFAULTS = {
  Hikvision: { port: 80, hasUsernamePassword: true, hasCommKey: false, hasNativeSdk: true },
  ZKTeco: { port: 4370, hasUsernamePassword: false, hasCommKey: true, hasNativeSdk: false }
};


export default function Devices() {
  const nav = useNavigate();
  const { invalidate } = useDeviceCache();
  const [devices, setDevices]         = useState([]);
  const [vendors, setVendors]         = useState([]);
  const [loading, setLoading]         = useState(true);
  const [showModal, setShowModal]     = useState(false);
  const [form, setForm]               = useState(EMPTY_FORM);
  const [submitting, setSubmitting]   = useState(false);
  const [formError, setFormError]     = useState('');
  const [toast, setToast]             = useState(null);
  const [actionId, setActionId]       = useState(null);
  
  const intervalRef = useRef(null);
  const mountedRef  = useRef(true);
  useEffect(() => { mountedRef.current = true; return () => { mountedRef.current = false; }; }, []);

  const notify = (message, type = 'success') => {
    setToast({ message, type });
    setTimeout(() => setToast(null), 3000);
  };

  const load = useCallback(async () => {
    try {
      const [dRes, vRes] = await Promise.all([devicesApi.getAll(), devicesApi.getVendors()]);
      if (!mountedRef.current) return;
      if (dRes?.success) setDevices(dRes.data || []);
      if (vRes?.success)  setVendors(vRes.data || []);
    } catch (e) { console.error(e); }
    finally { if (mountedRef.current) setLoading(false); }
  }, []);

  // Fix 13: Remove [load] from dependencies and use ref for interval
  useEffect(() => { 
    load(); 
    intervalRef.current = setInterval(load, 8000); 
    return () => { 
      if (intervalRef.current) clearInterval(intervalRef.current); 
    }; 
  }, []); // Empty deps - run once on mount

  async function handleConnect(e) {
    e.preventDefault();
    setSubmitting(true); setFormError('');
    try {
      const normalizedOptions = {
        ...form.options,
        username: String(form.options?.username || '').trim(),
        password: String(form.options?.password || ''),
        useNativeSdk: form.vendorName === 'Hikvision'
          ? Boolean(form.options?.useNativeSdk)
          : false
      };
      const payload = {
        IpAddress: String(form.ipAddress || '').trim(),
        Port: +form.port,
        VendorName: form.vendorName,
        Options: normalizedOptions,
        options: normalizedOptions
      };
      const r = await devicesApi.connect(payload);
      if (r?.success) {
        setShowModal(false); setForm(EMPTY_FORM);
        notify('Device connected successfully');
        load();
      } else {
        setFormError(r?.message || r?.error || 'Connection failed');
      }
    } catch (err) { setFormError(err.message); }
    finally { setSubmitting(false); }
  }

  async function doAction(fn, id, msg) {
    setActionId(id + fn.toString());
    try {
      const r = await fn(id);
      if (r?.success !== false) {
        // Clear cached data for this device so Attendance/Users pages don't show stale data
        if (fn === devicesApi.disconnect) invalidate(id);
        notify(msg);
        load();
      } else {
        const raw = String(r?.message || '');
        if (raw.includes('0x8007000B')) {
          notify('Operation not supported in current SDK architecture (x86/x64 mismatch)', 'error');
        } else {
          notify(r?.message || 'Action failed', 'error');
        }
      }
    } catch { notify('Action failed', 'error'); }
    finally { setActionId(null); }
  }

  async function disconnectAll() {
    if (!confirm('Disconnect all devices?')) return;
    try {
      await devicesApi.disconnectAll();
      invalidate(); // clear cache for all devices
      notify('All devices disconnected'); load();
    } catch { notify('Failed', 'error'); }
  }

  if (loading && devices.length === 0) return <Spinner />;

  return (
    <div>
      <PageHeader title="Devices" subtitle={`${devices.length} device(s) · ${vendors.length} vendor(s)`}>
        <Btn variant="ghost" icon={RefreshCw} onClick={load}>Refresh</Btn>
        {devices.length > 0 && <Btn variant="danger" icon={Unplug} onClick={disconnectAll} size="md">Disconnect All</Btn>}
        <Btn icon={Plus} onClick={() => { setShowModal(true); setFormError(''); }}>Connect Device</Btn>
      </PageHeader>

      <Card>
        <Table headers={['Device', 'IP Address', 'Vendor', 'Status', 'Actions']}
          empty={devices.length === 0 ? <EmptyState icon={Cpu} title="No devices" subtitle='Click "Connect Device" to add one' /> : null}
        >
          {devices.map((d, i) => {
            const id     = d.deviceId || d.DeviceId || `dev-${i}`;
            const ip     = d.ipAddress || d.IpAddress;
            const port   = d.port || d.Port;
            const vendor = d.vendorName || d.VendorName;
            const status = d.status || d.Status;

            return (
              <tr key={id} className="hover:bg-gray-50 transition-colors">
                <td className="px-4 py-3">
                  <div className="flex items-center gap-2.5">
                    <div className="w-8 h-8 bg-blue-50 rounded-lg flex items-center justify-center">
                      <Cpu size={14} className="text-blue-600" />
                    </div>
                    <div>
                      <p className="font-medium text-gray-800 text-sm">{id}</p>
                      <p className="text-xs text-gray-400">{vendor}</p>
                    </div>
                  </div>
                </td>
                <td className="px-4 py-3 text-sm text-gray-600">{ip}{port ? `:${port}` : ''}</td>
                <td className="px-4 py-3">
                  <span className="text-xs bg-gray-100 text-gray-600 px-2 py-0.5 rounded-full">{vendor}</span>
                </td>
                <td className="px-4 py-3"><Badge status={status} /></td>
                <td className="px-4 py-3">
                  <div className="flex items-center gap-1">
                    <Btn size="sm" variant="ghost" icon={Info}      onClick={() => nav(`/devices/${encodeURIComponent(id)}`)} title="Details" />
                    <Btn size="sm" variant="ghost" icon={Clock}     onClick={() => doAction(devicesApi.syncTime,  id, 'Time synced')}    title="Sync Time" />
                    <Btn size="sm" variant="ghost" icon={RotateCcw} onClick={() => doAction(devicesApi.reboot,   id, 'Rebooting…')}      title="Reboot" />
                    <Btn size="sm" variant="danger" icon={PowerOff}  onClick={() => doAction(devicesApi.disconnect, id, 'Disconnected')} title="Disconnect" />
                  </div>
                </td>
              </tr>
            );
          })}
        </Table>
      </Card>

      {/* Connect Modal */}
      {showModal && (
        <Modal title="Connect Device"
          onClose={() => setShowModal(false)}
          footer={
            <div className="flex gap-2 justify-end">
              <Btn variant="ghost" onClick={() => setShowModal(false)}>Cancel</Btn>
              <Btn type="submit" disabled={submitting} onClick={handleConnect}>
                {submitting ? 'Connecting…' : 'Connect'}
              </Btn>
            </div>
          }
        >
          <form onSubmit={handleConnect} className="space-y-4">
            {formError && <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-sm text-red-700">{formError}</div>}
            <Select label="Vendor" value={form.vendorName} 
              onChange={e => {
                const vendor = e.target.value;
                const defaults = VENDOR_DEFAULTS[vendor] || VENDOR_DEFAULTS.Hikvision;
                setForm({ 
                  ...form, 
                  vendorName: vendor, 
                  port: defaults.port,
                  options: { 
                    username: defaults.hasUsernamePassword ? 'admin' : '', 
                    password: '', 
                    useNativeSdk: defaults.hasNativeSdk, 
                    commPassword: ''
                  }
                });
              }}>
              {vendors.map(v => <option key={v} value={v}>{v}</option>)}
            </Select>
            <div className="grid grid-cols-3 gap-3">
              <div className="col-span-2">
                <Input label="IP Address" placeholder="192.168.1.25" required value={form.ipAddress}
                  onChange={e => setForm({ ...form, ipAddress: e.target.value })} />
              </div>
              <Input label="Port" type="number" value={form.port}
                onChange={e => setForm({ ...form, port: +e.target.value })} />
            </div>
            
            {/* ZKTeco: Comm Key only */}
            {form.vendorName === 'ZKTeco' && (
              <div>
                <Input label="Comm Key" type="password" placeholder="0" value={form.options.commPassword}
                  onChange={e => setForm({ ...form, options: { ...form.options, commPassword: e.target.value } })} />
                <p className="text-xs text-gray-500 mt-1">ZKTeco communication key (leave empty if no password is set on the device)</p>
              </div>
            )}
            
            {/* Hikvision/others: Username/Password */}
            {form.vendorName !== 'ZKTeco' && (
              <div className="grid grid-cols-2 gap-3">
                <Input label="Username" value={form.options.username}
                  onChange={e => setForm({ ...form, options: { ...form.options, username: e.target.value } })} />
                <Input label="Password" type="password" value={form.options.password}
                  onChange={e => setForm({ ...form, options: { ...form.options, password: e.target.value } })} />
              </div>
            )}
            
            {form.vendorName === 'Hikvision' && (
              <label className="flex items-center gap-2 text-sm text-gray-700 cursor-pointer">
                <input type="checkbox" checked={form.options.useNativeSdk}
                  onChange={e => setForm({ ...form, options: { ...form.options, useNativeSdk: e.target.checked } })}
                  className="w-4 h-4 accent-blue-600 rounded" />
                Use Native SDK (port 8000)
              </label>
            )}
          </form>
        </Modal>
      )}

      {toast && <Toast message={toast.message} type={toast.type} onClose={() => setToast(null)} />}
    </div>
  );
}
