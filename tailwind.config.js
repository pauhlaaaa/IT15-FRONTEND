/** @type {import('tailwindcss').Config} */
module.exports = {
  content: [
    "./Pages/**/*.{html,cshtml}",
    "./Views/**/*.{html,cshtml}",
    "./wwwroot/**/*.{js,html}",
  ],
  theme: {
    extend: {
      colors: {
        'book-blue': '#1e40af',
        'book-orange': '#f97316',
        'book-cream': '#fef3c7',
        'book-beige': '#f5f5dc',
      },
      fontFamily: {
        'serif': ['Georgia', 'serif'],
        'sans': ['Inter', 'sans-serif'],
      },
    },
  },
  plugins: [],
}
