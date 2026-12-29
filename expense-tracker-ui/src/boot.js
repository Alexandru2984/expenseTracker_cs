// Runs before the first paint: the chosen theme, and no public page for somebody who is signed in.
try {
  var theme = localStorage.getItem('theme'), root = document.documentElement
  if (theme ? theme === 'dark' : matchMedia('(prefers-color-scheme: dark)').matches) root.classList.add('dark')
  if (localStorage.getItem('returning') === '1') root.classList.add('returning')
} catch (error) { /* Without storage the page starts light and complete. */ }
