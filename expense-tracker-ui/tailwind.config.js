/** @type {import('tailwindcss').Config} */
export default {
  darkMode: 'class',
  content: ['./index.html', './src/**/*.{vue,js}'],
  theme: {
    extend: {
      // Every colour is a token from src/style.css, so both themes share the same markup.
      colors: Object.fromEntries(['bg', 'soft', 'line', 'ink', 'muted', 'pen', 'pen-soft', 'on-pen', 'mark', 'good', 'bad', 'bad-soft', 'warn', 'warn-soft', 'series', 'series-2']
        .map(name => [name, `var(--${name})`])),
      fontFamily: { sans: ['"Manrope Variable"', 'system-ui', '-apple-system', '"Segoe UI"', 'sans-serif'] },
      fontSize: { xs: ['0.8125rem', '1.25rem'], sm: ['0.9375rem', '1.45rem'] },
      maxWidth: { page: '1240px' }
    }
  },
  plugins: []
}
