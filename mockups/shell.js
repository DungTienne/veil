/* Veil mockup shell: title bar + Store-like navigation rail + theme switcher.
   Each page: <body data-page="clean|paste|rules|settings"> <div class="app" id="app"><main class="content">...</main></div> */
(function () {
  const params = new URLSearchParams(location.search);
  const theme = params.get('theme');
  if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme;

  const LOGO = '<svg viewBox="0 0 64 64" aria-hidden="true"><rect x="2" y="2" width="60" height="60" rx="14" fill="#12161B"/><path d="M15 15 L32 50 L49 15" fill="none" stroke="#fff" stroke-width="8" stroke-linecap="round" stroke-linejoin="round"/><rect x="8" y="26" width="48" height="9" fill="var(--accent)"/></svg>';

  const nav = [
    { id: 'clean', href: 'clean-files.html', icon: 'broom', label: 'Làm sạch file' },
    { id: 'paste', href: 'paste-text.html', icon: 'clipboard_paste', label: 'Dán văn bản' },
    { id: 'rules', href: 'rules.html', icon: 'options', label: 'Quy tắc' },
    { id: 'compare', href: '#', icon: 'branch_compare', label: 'So sánh', disabled: true, hidden: true },
  ];

  document.addEventListener('DOMContentLoaded', () => {
    const app = document.getElementById('app');
    const page = document.body.dataset.page;
    const q = theme ? `?theme=${theme}` : '';
    const link = n => `<a href="${n.href}${n.href === '#' ? '' : q}" class="${n.id === page ? 'active' : ''} ${n.disabled ? 'disabled' : ''}" ${n.hidden ? 'hidden' : ''}>
        <i data-icon="${n.icon}" data-variant="${n.id === page ? 'filled' : 'regular'}" data-size="24"></i><span>${n.label}</span></a>`;

    app.insertAdjacentHTML('afterbegin', `
      <header class="titlebar">
        <div class="brand">${LOGO}<span>Veil</span></div>
        <div class="spacer"></div>
        <div class="caption-btns"><span>&#x2014;</span><span>&#x2610;</span><span class="close">&#x2715;</span></div>
      </header>
      <nav class="rail" aria-label="Điều hướng">
        ${nav.map(link).join('')}
        <div class="rail-spacer"></div>
        ${link({ id: 'settings', href: 'settings.html', icon: 'settings', label: 'Cài đặt' })}
      </nav>`);

    const here = location.pathname.split('/').pop();
    document.body.insertAdjacentHTML('beforeend', `
      <div class="mock-switch" title="Chỉ có trong mockup">
        <a href="index.html${q}">Mục lục</a>
        <a href="${here}" class="${!theme ? 'on' : ''}">Hệ thống</a>
        <a href="${here}?theme=light" class="${theme === 'light' ? 'on' : ''}">Sáng</a>
        <a href="${here}?theme=dark" class="${theme === 'dark' ? 'on' : ''}">Tối</a>
      </div>`);

    // keep theme param on in-page links between mockup pages
    if (theme) document.querySelectorAll('a[href$=".html"]').forEach(a => { if (!a.href.includes('theme=')) a.href += q; });
    if (window.veilRenderIcons) veilRenderIcons();
  });
})();
