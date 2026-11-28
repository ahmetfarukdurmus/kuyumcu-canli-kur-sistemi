/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,jsx,ts,tsx}'],
  theme: {
    extend: {
      colors: {
        appBg: '#F8FAFC',
        surface: '#FFFFFF',
        borderLight: '#E2E8F0',
        inkPrimary: '#0F172A',
        inkSecondary: '#475569',
        upGreen: '#16A34A',
        downRed: '#DC2626',
        goldAccent: '#B45309',
      },
      fontFamily: {
        sans: ['Inter', 'system-ui', '-apple-system', 'BlinkMacSystemFont', 'Segoe UI', 'Roboto', 'sans-serif'],
      },
      keyframes: {
        flashUp: {
          '0%': { backgroundColor: 'rgba(22, 163, 74, 0.22)' },
          '35%': { backgroundColor: 'rgba(22, 163, 74, 0.14)' },
          '100%': { backgroundColor: 'transparent' },
        },
        flashDown: {
          '0%': { backgroundColor: 'rgba(220, 38, 38, 0.22)' },
          '35%': { backgroundColor: 'rgba(220, 38, 38, 0.14)' },
          '100%': { backgroundColor: 'transparent' },
        },
      },
      animation: {
        'flash-up': 'flashUp 1s ease-out',
        'flash-down': 'flashDown 1s ease-out',
      },
    },
  },
  plugins: [],
};
