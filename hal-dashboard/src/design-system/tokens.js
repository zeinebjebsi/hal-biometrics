// Shared design tokens — single source of truth for colors, radius, and font sizes.
// Use these in component logic (e.g. to pick a variant's Tailwind classes).
// Never use raw hex values in JSX — use the Tailwind class names from the maps below.

export const colors = {
  brand:   { 50: '#E6F1FB', 400: '#378ADD', 600: '#185FA5' },
  success: { bg: '#EAF3DE', text: '#3B6D11', dot: '#639922' },
  warning: { bg: '#FAEEDA', text: '#854F0B', dot: '#BA7517' },
  danger:  { bg: '#FCEBEB', text: '#791F1F', dot: '#E24B4A' },
  neutral: { bg: '#F1EFE8', text: '#444441', dot: '#888780' },
};

export const radius = { sm: '6px', md: '8px', lg: '12px', full: '9999px' };
export const font   = { sm: '12px', base: '13px', md: '14px', lg: '15px' };

// Tailwind class maps — use these instead of hardcoded hex in JSX
export const badgeVariants = {
  success:  { bg: 'bg-green-100 dark:bg-green-900/30',  text: 'text-green-700 dark:text-green-400',  dot: 'bg-green-500',  border: 'border-green-200 dark:border-green-700' },
  warning:  { bg: 'bg-amber-100 dark:bg-amber-900/30',  text: 'text-amber-700 dark:text-amber-400',  dot: 'bg-amber-500',  border: 'border-amber-200 dark:border-amber-700' },
  danger:   { bg: 'bg-red-100 dark:bg-red-900/30',      text: 'text-red-700 dark:text-red-400',      dot: 'bg-red-500',    border: 'border-red-200 dark:border-red-700' },
  neutral:  { bg: 'bg-gray-100 dark:bg-gray-800',       text: 'text-gray-600 dark:text-gray-300',    dot: 'bg-gray-400',   border: 'border-gray-200 dark:border-gray-700' },
  info:     { bg: 'bg-blue-100 dark:bg-blue-900/30',    text: 'text-blue-700 dark:text-blue-400',    dot: 'bg-blue-500',   border: 'border-blue-200 dark:border-blue-700' },
  admin:    { bg: 'bg-blue-100 dark:bg-blue-900/30',    text: 'text-blue-700 dark:text-blue-400',    dot: 'bg-blue-500',   border: 'border-blue-200 dark:border-blue-700' },
  operator: { bg: 'bg-amber-100 dark:bg-amber-900/30',  text: 'text-amber-700 dark:text-amber-400',  dot: 'bg-amber-500',  border: 'border-amber-200 dark:border-amber-700' },
};

export const avatarPalette = [
  { bg: 'bg-blue-100 dark:bg-blue-900/50',   text: 'text-blue-700 dark:text-blue-300' },
  { bg: 'bg-green-100 dark:bg-green-900/50', text: 'text-green-700 dark:text-green-300' },
  { bg: 'bg-amber-100 dark:bg-amber-900/50', text: 'text-amber-700 dark:text-amber-300' },
  { bg: 'bg-pink-100 dark:bg-pink-900/50',   text: 'text-pink-700 dark:text-pink-300' },
  { bg: 'bg-violet-100 dark:bg-violet-900/50', text: 'text-violet-700 dark:text-violet-300' },
  { bg: 'bg-orange-100 dark:bg-orange-900/50', text: 'text-orange-700 dark:text-orange-300' },
];
