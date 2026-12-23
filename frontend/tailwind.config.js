/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,jsx,ts,tsx}'],
  theme: {
    extend: {
      colors: {
        // Bilsoft 2025 Kurumsal Renk Sistemi
        bilsoft: {
          brand: '#023E8A',
          50: '#E5F0FF',
          100: '#B0D2FE',
          200: '#7CB4FD',
          300: '#509AFF',
          400: '#0062E0',
          500: '#0055C7',
          600: '#003895',
          700: '#02387E',
          800: '#023374',
          900: '#011F4B',
        },
        turmeric: {
          DEFAULT: '#F48220',
          50: '#FFF4D8',
          100: '#FFEFC7',
          200: '#FEE2AB',
          300: '#FFD583',
          400: '#F79D4F',
          500: '#F6943F',
          700: '#E16F0B',
          900: '#A95308',
        },
        pagoda: {
          DEFAULT: '#007D8C',
          pastel: '#CBF1F3',
        },
        bsNeutral: {
          50: '#FFFFFF',
          100: '#F3F3F4',
          200: '#E4E4E7',
          300: '#A6AAB4',
          400: '#808392',
          500: '#616371',
          600: '#494D5F',
          700: '#28283A',
          800: '#1D1F2A',
          900: '#010109',
        },
        bsSuccess: {
          50: '#ECFCF2',
          500: '#1EA853',
          600: '#178541',
          700: '#116130',
        },
        bsWarning: {
          50: '#FFEFC7',
          500: '#FFA41B',
          600: '#F09000',
        },
        bsError: {
          50: '#F8D9DF',
          500: '#E73A41',
          600: '#B91228',
          700: '#8D1932',
        },
        // Geriye uyumlu kısa adlar
        appBg: '#F3F3F4',
        surface: '#FFFFFF',
        borderLight: '#E4E4E7',
        inkPrimary: '#010109',
        inkSecondary: '#616371',
        upGreen: '#178541',
        downRed: '#B91228',
      },
      fontFamily: {
        sans: ['Plus Jakarta Sans', 'Inter', 'system-ui', '-apple-system', 'BlinkMacSystemFont', 'Segoe UI', 'Roboto', 'sans-serif'],
      },
      keyframes: {
        flashUp: {
          '0%': { backgroundColor: 'rgba(30, 168, 83, 0.22)' },
          '35%': { backgroundColor: 'rgba(30, 168, 83, 0.12)' },
          '100%': { backgroundColor: 'transparent' },
        },
        flashDown: {
          '0%': { backgroundColor: 'rgba(231, 58, 65, 0.22)' },
          '35%': { backgroundColor: 'rgba(231, 58, 65, 0.12)' },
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
