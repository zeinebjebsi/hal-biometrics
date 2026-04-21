/** @type {import('tailwindcss').Config} */
export default {
  content: [
    "./index.html",
    "./src/**/*.{js,ts,jsx,tsx}",
  ],
  theme: {
    extend: {
      colors: {
        primary: {
          50: '#eff6ff',
          100: '#dbeafe',
          200: '#bfdbfe',
          300: '#93c5fd',
          400: '#60a5fa',
          500: '#3b82f6',
          600: '#2563eb',
          700: '#1d4ed8',
          800: '#1e40af',
          900: '#1e3a8a',
        }
      },
      keyframes: {
        'slide-in':  { '0%': { transform: 'translateX(110%)', opacity: '0' }, '100%': { transform: 'translateX(0)', opacity: '1' } },
        'slide-out': { '0%': { transform: 'translateX(0)',    opacity: '1' }, '100%': { transform: 'translateX(110%)', opacity: '0' } },
      },
      animation: {
        'slide-in':  'slide-in 0.25s ease-out',
        'slide-out': 'slide-out 0.2s ease-in forwards',
      },
    },
  },
  plugins: [],
}
