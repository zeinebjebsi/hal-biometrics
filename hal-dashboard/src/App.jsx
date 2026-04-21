import { useState } from 'react';
import { BrowserRouter as Router, Routes, Route, Link, useLocation, Navigate } from 'react-router-dom';
import {
  LayoutDashboard, Cpu, Users as UsersIcon, Calendar, Activity,
  Menu, X, DoorOpen, Radio, HeartPulse, FileText, Database, LogOut,
} from 'lucide-react';
import { ToastProvider } from './hooks/useToast';
import ToastContainer from './components/ToastContainer';
import { useDeviceHealth } from './hooks/useDeviceHealth';
import { AuthProvider, useAuth } from './context/AuthContext';
import ProtectedRoute from './components/ProtectedRoute';
import Dashboard    from './pages/Dashboard';
import Devices      from './pages/Devices';
import DeviceDetail from './pages/DeviceDetail';
import UsersPage    from './pages/Users';
import Attendance   from './pages/Attendance';
import Enrollment   from './pages/Enrollment';
import Doors        from './pages/Doors';
import LiveEvents   from './pages/LiveEvents';
import Health       from './pages/Health';
import Audit        from './pages/Audit';
import Backup       from './pages/Backup';
import Login        from './pages/Login';

// ── Badge counter ─────────────────────────────────────────────────────────────
function NavBadge({ count }) {
  if (!count) return null;
  return (
    <span className="ml-auto min-w-[18px] h-[18px] bg-red-500 text-white text-[10px] font-bold rounded-full flex items-center justify-center px-1">
      {count > 9 ? '9+' : count}
    </span>
  );
}

// ── Sidebar ───────────────────────────────────────────────────────────────────
function SidebarContent({ onClose }) {
  const location = useLocation();
  const { deviceBadge, backupBadge } = useDeviceHealth();
  const { user, logout } = useAuth();

  const menuItems = [
    { path: '/',           icon: LayoutDashboard, label: 'Dashboard' },
    { path: '/devices',    icon: Cpu,             label: 'Devices',    badge: deviceBadge },
    { path: '/users',      icon: UsersIcon,       label: 'Users' },
    { path: '/attendance', icon: Calendar,        label: 'Attendance' },
    { path: '/doors',      icon: DoorOpen,        label: 'Doors' },
    { path: '/events',     icon: Radio,           label: 'Live Events' },
    { path: '/health',     icon: HeartPulse,      label: 'Health' },
    { path: '/audit',      icon: FileText,        label: 'Audit' },
    { path: '/backup',     icon: Database,        label: 'Backup',     badge: backupBadge },
  ];

  return (
    <>
      <div className="p-6 border-b border-gray-100 flex items-center justify-between">
        <div>
          <h1 className="text-xl font-bold text-blue-600">HAL Admin</h1>
          <p className="text-xs text-gray-400 mt-0.5">Device Management</p>
        </div>
        {onClose && (
          <button onClick={onClose} className="p-1 rounded-lg hover:bg-gray-100 lg:hidden">
            <X size={20} className="text-gray-500" />
          </button>
        )}
      </div>

      <nav className="p-3 flex-1 overflow-y-auto">
        {menuItems.map(item => {
          const Icon = item.icon;
          const isActive = location.pathname === item.path ||
            (item.path !== '/' && location.pathname.startsWith(item.path));
          return (
            <Link
              key={item.path}
              to={item.path}
              onClick={onClose}
              className={`flex items-center gap-3 px-3 py-2.5 rounded-lg mb-0.5 text-sm transition-colors ${
                isActive
                  ? 'bg-blue-50 text-blue-600 font-medium'
                  : 'text-gray-600 hover:bg-gray-50'
              }`}>
              <Icon size={18} />
              <span className="flex-1">{item.label}</span>
              {item.badge > 0 && <NavBadge count={item.badge} />}
            </Link>
          );
        })}
      </nav>

      <div className="p-4 border-t border-gray-100 space-y-1">
        {/* Current user */}
        <div className="flex items-center gap-3 px-3 py-2 text-gray-500 text-sm">
          <Activity size={16} />
          <span className="flex-1 truncate">{user?.username ?? 'admin'}</span>
          <span className="w-2 h-2 bg-green-500 rounded-full flex-shrink-0" />
        </div>
        {/* Logout */}
        <button
          onClick={logout}
          className="w-full flex items-center gap-3 px-3 py-2 text-sm text-gray-500 hover:bg-red-50 hover:text-red-600 rounded-lg transition-colors"
        >
          <LogOut size={16} />
          <span>Logout</span>
        </button>
      </div>
    </>
  );
}

// ── Protected app shell ───────────────────────────────────────────────────────
function AppShell() {
  const [sidebarOpen, setSidebarOpen] = useState(false);

  return (
    <div className="flex min-h-screen bg-gray-50">

      {/* Desktop sidebar */}
      <aside className="hidden lg:flex lg:flex-col w-60 bg-white shadow-sm border-r border-gray-100 min-h-screen flex-shrink-0">
        <SidebarContent />
      </aside>

      {/* Mobile overlay */}
      {sidebarOpen && (
        <div className="fixed inset-0 bg-black/40 z-30 lg:hidden" onClick={() => setSidebarOpen(false)} />
      )}

      {/* Mobile drawer */}
      <aside className={`fixed top-0 left-0 h-full w-60 bg-white shadow-xl z-40 flex flex-col transform transition-transform duration-300 lg:hidden ${sidebarOpen ? 'translate-x-0' : '-translate-x-full'}`}>
        <SidebarContent onClose={() => setSidebarOpen(false)} />
      </aside>

      {/* Main */}
      <div className="flex-1 flex flex-col min-w-0">
        {/* Mobile topbar */}
        <header className="lg:hidden flex items-center gap-4 px-4 py-3 bg-white shadow-sm border-b border-gray-100 sticky top-0 z-20">
          <button onClick={() => setSidebarOpen(true)} className="p-2 rounded-lg hover:bg-gray-100">
            <Menu size={20} className="text-gray-600" />
          </button>
          <h1 className="text-lg font-bold text-blue-600">HAL Admin</h1>
        </header>

        <main className="flex-1 p-4 sm:p-6 lg:p-8 overflow-auto">
          <Routes>
            <Route path="/"                   element={<Dashboard />} />
            <Route path="/devices"            element={<Devices />} />
            <Route path="/devices/:deviceId"  element={<DeviceDetail />} />
            <Route path="/users"              element={<UsersPage />} />
            <Route path="/attendance"         element={<Attendance />} />
            <Route path="/enrollment"         element={<Enrollment />} />
            <Route path="/doors"              element={<Doors />} />
            <Route path="/events"             element={<LiveEvents />} />
            <Route path="/health"             element={<Health />} />
            <Route path="/audit"              element={<Audit />} />
            <Route path="/backup"             element={<Backup />} />
            <Route path="*"                   element={<Navigate to="/" replace />} />
          </Routes>
        </main>
      </div>

      <ToastContainer />
    </div>
  );
}

// ── Root ──────────────────────────────────────────────────────────────────────
export default function App() {
  return (
    <Router>
      <AuthProvider>
        <ToastProvider>
          <Routes>
            {/* Public route */}
            <Route path="/login" element={<Login />} />

            {/* All other routes require auth */}
            <Route
              path="/*"
              element={
                <ProtectedRoute>
                  <AppShell />
                </ProtectedRoute>
              }
            />
          </Routes>
        </ToastProvider>
      </AuthProvider>
    </Router>
  );
}
