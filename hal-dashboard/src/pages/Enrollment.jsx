import { useEffect, useState, useCallback } from 'react';
import { 
  CreditCard, Fingerprint, UserPlus, Scan, CheckCircle, XCircle, 
  Users, IdCard, Trash2, RefreshCw, Save, Eye, AlertCircle,
  ChevronRight, ChevronDown
} from 'lucide-react';
import { devicesApi, usersApi } from '../services/api';
import { PageHeader, Btn, Card, Input, Select, Toast, Badge, Modal, EmptyState, Spinner } from '../components/ui';

const BASE = 'http://localhost:8080/api';

async function post(url, body) {
  const r = await fetch(BASE + url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  return r.json();
}

export default function Enrollment() {
  const [devices, setDevices] = useState([]);
  const [selectedDevice, setSelectedDevice] = useState('');
  const [users, setUsers] = useState([]);
  const [selectedUser, setSelectedUser] = useState('');
  const [loading, setLoading] = useState(true);
  const [toast, setToast] = useState(null);
  const notify = (m, t = 'success') => { setToast({ message: m, type: t }); setTimeout(() => setToast(null), 3000); };

  // Card state
  const [readingCard, setReadingCard] = useState(false);
  const [cardNumber, setCardNumber] = useState('');
  const [userCards, setUserCards] = useState([]);

  // Biometric summary state
  const [userSummary, setUserSummary] = useState(null);
  const [showSummary, setShowSummary] = useState(false);

  // Fingerprint state
  const [scanningFp, setScanningFp] = useState(false);
  const [fpStatus, setFpStatus] = useState('');
  const [fpIndex, setFpIndex] = useState(0);

  // Face state
  const [scanningFace, setScanningFace] = useState(false);
  const [faceStatus, setFaceStatus] = useState('');

  // Advanced enrollment state
  const [showAdvanced, setShowAdvanced] = useState(false);
  const [newUser, setNewUser] = useState({ userId: '', name: '', privilege: 0 });
  const [enrolledCards, setEnrolledCards] = useState([]);
  const [enrolledFps, setEnrolledFps] = useState([]);
  const [enrolledFace, setEnrolledFace] = useState(false);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (r?.success) {
        setDevices(r.data || []);
        if (r.data?.length) setSelectedDevice(r.data[0].deviceId || r.data[0].DeviceId);
      }
    });
  }, []);

  const loadUsers = useCallback(async () => {
    if (!selectedDevice) return;
    const r = await usersApi.getAll(selectedDevice);
    if (r?.success) setUsers(r.data || []);
    setLoading(false);
  }, [selectedDevice]);

  useEffect(() => { loadUsers(); }, [loadUsers]);

  // ── A. Cards ───────────────────────────────────────────────────────────────
  async function readCard() {
    if (!selectedDevice) { notify('Select device first', 'warning'); return; }
    setReadingCard(true); setCardNumber('');
    try {
      const r = await post(`/devices/${selectedDevice}/cards/read`, {});
      if (r?.success) { setCardNumber(r.data); notify('Card read: ' + r.data); }
      else notify(r?.message || 'No card read', 'error');
    } catch { notify('Error reading card', 'error'); }
    finally { setReadingCard(false); }
  }

  async function assignCard() {
    if (!selectedDevice || !selectedUser || !cardNumber) { notify('Select device, user and read card first', 'warning'); return; }
    try {
      const r = await post(`/devices/${selectedDevice}/users/${selectedUser}/cards`, { cardNumber });
      if (r?.success) { notify('Card assigned'); loadUserCards(); }
      else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error assigning card', 'error'); }
  }

  async function removeCard(cardNum) {
    if (!selectedDevice || !selectedUser) return;
    try {
      const r = await fetch(`${BASE}/devices/${selectedDevice}/users/${selectedUser}/cards`, {
        method: 'DELETE', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ cardNumber: cardNum })
      }).then(r => r.json());
      if (r?.success) { notify('Card removed'); loadUserCards(); }
      else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error removing card', 'error'); }
  }

  async function loadUserCards() {
    if (!selectedDevice || !selectedUser) return;
    try {
      const r = await fetch(`${BASE}/devices/${selectedDevice}/users/${selectedUser}/cards`).then(r => r.json());
      if (r?.success) setUserCards(r.data || []);
    } catch {}
  }

  // ── B. User Biometric Summary ──────────────────────────────────────────────
  async function loadUserSummary() {
    if (!selectedDevice || !selectedUser) { notify('Select device and user', 'warning'); return; }
    try {
      const r = await fetch(`${BASE}/devices/${selectedDevice}/users/${selectedUser}`).then(r => r.json());
      if (r?.success) {
        setUserSummary(r.data);
        setShowSummary(true);
      }
    } catch { notify('Error loading summary', 'error'); }
  }

  // ── C. Fingerprint ─────────────────────────────────────────────────────────
  async function scanFingerprint() {
    if (!selectedDevice) { notify('Select device', 'warning'); return; }
    setScanningFp(true); setFpStatus('Place finger on sensor...');
    try {
      const r = await post(`/devices/${selectedDevice}/fingerprint/scan`, { fingerIndex: fpIndex });
      if (r?.success) {
        setFpStatus('Fingerprint captured successfully');
        notify('Fingerprint scanned');
        if (showAdvanced) setEnrolledFps(prev => [...prev, fpIndex]);
      } else {
        setFpStatus(r?.message || 'Scan failed');
        notify(r?.message || 'Scan failed', 'error');
      }
    } catch { setFpStatus('Error during scan'); notify('Error', 'error'); }
    finally { setScanningFp(false); }
  }

  // ── D. Face Enrollment ─────────────────────────────────────────────────────
  async function scanFace() {
    if (!selectedDevice) { notify('Select device', 'warning'); return; }
    setScanningFace(true); setFaceStatus('Look at camera...');
    try {
      const r = await post(`/devices/${selectedDevice}/face/scan`, {});
      if (r?.success) {
        setFaceStatus('Face captured successfully');
        notify('Face scanned');
        if (showAdvanced) setEnrolledFace(true);
      } else {
        setFaceStatus(r?.message || 'Scan failed');
        notify(r?.message || 'Scan failed', 'error');
      }
    } catch { setFaceStatus('Error during scan'); notify('Error', 'error'); }
    finally { setScanningFace(false); }
  }

  // ── E. Advanced Enrollment ─────────────────────────────────────────────────
  async function saveAdvancedUser() {
    if (!selectedDevice || !newUser.userId || !newUser.name) { notify('Fill user ID and name', 'warning'); return; }
    setSaving(true);
    try {
      const r = await usersApi.add(selectedDevice, newUser);
      if (r?.success) {
        // Attach cards
        for (const c of enrolledCards) {
          await post(`/devices/${selectedDevice}/users/${newUser.userId}/cards`, { cardNumber: c });
        }
        // Attach fingerprints
        for (const f of enrolledFps) {
          await post(`/devices/${selectedDevice}/users/${newUser.userId}/fingerprint`, { fingerIndex: f, templateData: 'scanned' });
        }
        // Attach face
        if (enrolledFace) {
          await post(`/devices/${selectedDevice}/users/${newUser.userId}/face`, { templateData: 'scanned' });
        }
        notify('User enrolled successfully');
        setShowAdvanced(false);
        setNewUser({ userId: '', name: '', privilege: 0 });
        setEnrolledCards([]); setEnrolledFps([]); setEnrolledFace(false);
        loadUsers();
      } else notify(r?.message || 'Failed to create user', 'error');
    } catch (e) { notify('Validation error: ' + (e.message || 'Unknown'), 'error'); }
    finally { setSaving(false); }
  }

  if (loading) return <Spinner />;

  return (
    <div className="space-y-6">
      <PageHeader title="Enrollment" subtitle="Cards, fingerprints, faces and user profiles">
        <Select value={selectedDevice} onChange={e => setSelectedDevice(e.target.value)}>
          {devices.map(d => <option key={d.deviceId || d.DeviceId} value={d.deviceId || d.DeviceId}>{d.deviceId || d.DeviceId}</option>)}
        </Select>
        <Btn variant="ghost" icon={RefreshCw} onClick={loadUsers}>Refresh</Btn>
        <Btn icon={UserPlus} onClick={() => setShowAdvanced(true)}>Advanced Enrollment</Btn>
      </PageHeader>

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        {/* A. Cards Section */}
        <Card className="p-5">
          <h3 className="font-semibold text-gray-800 mb-4 flex items-center gap-2">
            <CreditCard size={18} className="text-blue-600" /> Cards
          </h3>
          <div className="space-y-4">
            <div className="flex gap-2">
              <Btn onClick={readCard} disabled={readingCard} icon={Scan}>
                {readingCard ? 'Reading...' : 'Read Card'}
              </Btn>
              {cardNumber && (
                <>
                  <Input value={cardNumber} readOnly className="w-40 text-sm" />
                  <Select value={selectedUser} onChange={e => { setSelectedUser(e.target.value); loadUserCards(); }}>
                    <option value="">Select user...</option>
                    {users.map(u => <option key={u.userId} value={u.userId}>{u.name} ({u.userId})</option>)}
                  </Select>
                  <Btn onClick={assignCard} disabled={!selectedUser}>Assign</Btn>
                </>
              )}
            </div>
            {selectedUser && (
              <div className="border rounded-lg p-3">
                <p className="text-xs font-medium text-gray-500 mb-2">User Cards</p>
                <div className="space-y-1">
                  {userCards.length === 0 ? <p className="text-sm text-gray-400">No cards</p> : userCards.map((c, i) => (
                    <div key={i} className="flex items-center justify-between bg-gray-50 px-2 py-1 rounded">
                      <span className="text-sm font-mono">{c}</span>
                      <Btn size="sm" variant="danger" icon={Trash2} onClick={() => removeCard(c)}>Remove</Btn>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>
        </Card>

        {/* B. User Biometric Summary */}
        <Card className="p-5">
          <h3 className="font-semibold text-gray-800 mb-4 flex items-center gap-2">
            <Users size={18} className="text-violet-600" /> User Biometric Summary
          </h3>
          <div className="space-y-3">
            <Select value={selectedUser} onChange={e => setSelectedUser(e.target.value)}>
              <option value="">Select user...</option>
              {users.map(u => <option key={u.userId} value={u.userId}>{u.name} ({u.userId})</option>)}
            </Select>
            <Btn onClick={loadUserSummary} disabled={!selectedUser} icon={Eye}>View Summary</Btn>
            {showSummary && userSummary && (
              <div className="grid grid-cols-3 gap-2 mt-3">
                <div className="bg-gray-50 rounded-lg p-3 text-center">
                  <p className="text-2xl font-bold text-blue-600">{userSummary.cardCount || 0}</p>
                  <p className="text-xs text-gray-500">Cards</p>
                </div>
                <div className="bg-gray-50 rounded-lg p-3 text-center">
                  <p className="text-2xl font-bold text-violet-600">{userSummary.fingerprintCount || 0}</p>
                  <p className="text-xs text-gray-500">Fingerprints</p>
                </div>
                <div className="bg-gray-50 rounded-lg p-3 text-center">
                  <p className="text-2xl font-bold text-green-600">{userSummary.faceCount || 0}</p>
                  <p className="text-xs text-gray-500">Faces</p>
                </div>
              </div>
            )}
          </div>
        </Card>

        {/* C. Fingerprint */}
        <Card className="p-5">
          <h3 className="font-semibold text-gray-800 mb-4 flex items-center gap-2">
            <Fingerprint size={18} className="text-amber-600" /> Fingerprint
          </h3>
          <div className="space-y-3">
            <Select value={fpIndex} onChange={e => setFpIndex(+e.target.value)}>
              {[0,1,2,3,4,5,6,7,8,9].map(i => <option key={i} value={i}>Finger {i}</option>)}
            </Select>
            <Btn onClick={scanFingerprint} disabled={scanningFp} icon={Fingerprint}>
              {scanningFp ? 'Scanning...' : 'Scan Fingerprint'}
            </Btn>
            {fpStatus && (
              <div className={`p-3 rounded-lg text-sm flex items-center gap-2 ${fpStatus.includes('success') ? 'bg-green-50 text-green-700' : 'bg-amber-50 text-amber-700'}`}>
                {fpStatus.includes('success') ? <CheckCircle size={16} /> : <AlertCircle size={16} />}
                {fpStatus}
              </div>
            )}
            <p className="text-xs text-gray-400 flex items-center gap-1">
              <AlertCircle size={12} /> Some devices may not support fingerprint enrollment via API
            </p>
          </div>
        </Card>

        {/* D. Face Enrollment */}
        <Card className="p-5">
          <h3 className="font-semibold text-gray-800 mb-4 flex items-center gap-2">
            <UserPlus size={18} className="text-green-600" /> Face Enrollment
          </h3>
          <div className="space-y-3">
            <Btn onClick={scanFace} disabled={scanningFace} icon={Scan}>
              {scanningFace ? 'Scanning...' : 'Scan Face'}
            </Btn>
            {faceStatus && (
              <div className={`p-3 rounded-lg text-sm flex items-center gap-2 ${faceStatus.includes('success') ? 'bg-green-50 text-green-700' : 'bg-gray-100 text-gray-700'}`}>
                {faceStatus.includes('success') ? <CheckCircle size={16} /> : <Scan size={16} />}
                {faceStatus}
              </div>
            )}
            <div className="border-2 border-dashed border-gray-200 rounded-lg h-32 flex items-center justify-center bg-gray-50">
              <span className="text-sm text-gray-400">Face preview will appear here</span>
            </div>
          </div>
        </Card>
      </div>

      {/* E. Advanced Enrollment Modal */}
      {showAdvanced && (
        <Modal title="Advanced Enrollment" onClose={() => setShowAdvanced(false)}
          footer={
            <div className="flex gap-2 justify-end">
              <Btn variant="ghost" onClick={() => setShowAdvanced(false)}>Cancel</Btn>
              <Btn onClick={saveAdvancedUser} disabled={saving} icon={Save}>
                {saving ? 'Saving...' : 'Save User'}
              </Btn>
            </div>
          }
        >
          <div className="space-y-4">
            <div className="grid grid-cols-2 gap-3">
              <Input label="User ID" value={newUser.userId} onChange={e => setNewUser({ ...newUser, userId: e.target.value })} />
              <Input label="Name" value={newUser.name} onChange={e => setNewUser({ ...newUser, name: e.target.value })} />
            </div>
            <Select label="Privilege" value={newUser.privilege} onChange={e => setNewUser({ ...newUser, privilege: +e.target.value })}>
              <option value={0}>User</option>
              <option value={1}>Admin</option>
            </Select>

            {/* Attach Cards */}
            <div className="border rounded-lg p-3">
              <p className="text-xs font-medium text-gray-500 mb-2">Attach Cards ({enrolledCards.length})</p>
              <div className="flex gap-2 mb-2">
                <Input placeholder="Card number" id="newCardInput" className="text-sm" />
                <Btn size="sm" onClick={() => {
                  const input = document.getElementById('newCardInput');
                  if (input.value) { setEnrolledCards([...enrolledCards, input.value]); input.value = ''; }
                }}>Add</Btn>
              </div>
              <div className="flex flex-wrap gap-1">
                {enrolledCards.map((c, i) => (
                  <span key={i} className="inline-flex items-center gap-1 px-2 py-1 bg-blue-50 text-blue-700 text-xs rounded">
                    {c}
                    <button onClick={() => setEnrolledCards(enrolledCards.filter((_, idx) => idx !== i))}>×</button>
                  </span>
                ))}
              </div>
            </div>

            {/* Attach Fingerprints */}
            <div className="border rounded-lg p-3">
              <p className="text-xs font-medium text-gray-500 mb-2">Attach Fingerprints ({enrolledFps.length})</p>
              <div className="flex gap-2">
                <Select value={fpIndex} onChange={e => setFpIndex(+e.target.value)}>
                  {[0,1,2,3,4,5,6,7,8,9].map(i => <option key={i} value={i}>Finger {i}</option>)}
                </Select>
                <Btn size="sm" onClick={() => { if (!enrolledFps.includes(fpIndex)) setEnrolledFps([...enrolledFps, fpIndex]); }}>Add</Btn>
              </div>
              <div className="flex flex-wrap gap-1 mt-2">
                {enrolledFps.map((f, i) => (
                  <span key={i} className="inline-flex items-center gap-1 px-2 py-1 bg-amber-50 text-amber-700 text-xs rounded">
                    Finger {f}
                    <button onClick={() => setEnrolledFps(enrolledFps.filter((_, idx) => idx !== i))}>×</button>
                  </span>
                ))}
              </div>
            </div>

            {/* Attach Face */}
            <div className="border rounded-lg p-3 flex items-center justify-between">
              <span className="text-sm text-gray-600">Attach Face</span>
              <Btn size="sm" variant={enrolledFace ? 'success' : 'ghost'} onClick={() => setEnrolledFace(!enrolledFace)}>
                {enrolledFace ? '✓ Enrolled' : 'Enroll Face'}
              </Btn>
            </div>
          </div>
        </Modal>
      )}

      {toast && <Toast message={toast.message} type={toast.type} onClose={() => setToast(null)} />}
    </div>
  );
}
