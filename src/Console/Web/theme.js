(() => {
  let theme = 'dark';
  try { if (localStorage.getItem('rackpilot.theme') === 'light') theme = 'light'; } catch {}
  document.documentElement.dataset.theme = theme;
  document.addEventListener('DOMContentLoaded', () => {
    const select = document.querySelector('#theme-select');
    select.value = theme;
    select.addEventListener('change', () => {
      theme = select.value === 'light' ? 'light' : 'dark';
      document.documentElement.dataset.theme = theme;
      try { localStorage.setItem('rackpilot.theme', theme); } catch {}
    });
  });
})();
