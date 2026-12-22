let routeToken = 0;

function onSessionExpired() {
  if (!state.me) return;
  state.me = null;
  showAuth('login');
  toast('Your session ended. Please sign in again.', true);
}

function showAuth(tab = 'login') {
  $('#shell').classList.add('hidden');
  $('#auth').classList.remove('hidden');

  const shelf = $('#authShelf');
  if (!shelf.children.length) {
    [0.9, 0.55, 0.75, 0.3, 0.65, 0.85, 0.45, 0.7].forEach((r) => shelf.append(h('div', { html: bagSvg(r, false).replace('#13262e', '#c9d8dd') })));
  }

  document.querySelectorAll('.tab').forEach((t) => {
    t.setAttribute('aria-selected', String(t.dataset.tab === tab));
    t.onclick = () => showAuth(t.dataset.tab);
  });

  const forms = {
    login: {
      fields: [{ name: 'username', label: 'Username', required: true, full: true }, { name: 'password', label: 'Password', type: 'password', required: true, full: true }],
      button: 'Sign in', url: '/api/auth/login',
      note: 'Staff accounts are created by an administrator. Donors and hospitals can sign themselves up using the other tabs.'
    },
    donor: {
      fields: [{ name: 'username', label: 'Choose a username', required: true, full: true },
        { name: 'password', label: 'Password', type: 'password', required: true, help: 'At least 8 characters with a letter and a digit.' },
        { name: 'confirm', label: 'Repeat password', type: 'password', required: true }],
      button: 'Create donor account', url: '/api/auth/signup/donor',
      note: 'You will give your personal details when you book your first donation.'
    },
    hospital: {
      fields: [{ name: 'hospital_name', label: 'Hospital name', required: true, full: true },
        { name: 'email', label: 'Email', type: 'email', required: true }, { name: 'phones', label: 'Phone numbers', required: true, help: 'Separate several with commas.' },
        { name: 'city', label: 'City', required: true }, { name: 'area', label: 'Area', required: true }, { name: 'zip_code', label: 'Zip code', required: true },
        { name: 'username', label: 'Choose a username', required: true }, { name: 'password', label: 'Password', type: 'password', required: true },
        { name: 'confirm', label: 'Repeat password', type: 'password', required: true }],
      button: 'Register hospital', url: '/api/auth/signup/hospital',
      note: 'Registering creates your hospital record and your login.'
    }
  };
  const cfg = forms[tab];
  const form = buildForm(cfg.fields);
  const error = h('p', { class: 'form-error', role: 'alert' });
  const button = h('button', { class: 'btn primary', type: 'submit' }, cfg.button);
  $('#authForm').replaceChildren(h('form', {
    onsubmit: async (e) => {
      e.preventDefault();
      error.textContent = '';
      const v = form.values();
      if ('confirm' in v) {
        if (v.password !== v.confirm) { error.textContent = 'The two passwords are not the same.'; return; }
        delete v.confirm;
      }
      button.disabled = true;
      try { state.me = await api.post(cfg.url, v); showApp(); }
      catch (ex) { error.textContent = ex.message; }
      button.disabled = false;
    }
  }, form.el, error, h('div', { class: 'modal-actions', style: 'justify-content:flex-start' }, button)));
  $('#authNote').textContent = cfg.note;
}

function showApp() {
  $('#auth').classList.add('hidden');
  $('#shell').classList.remove('hidden');
  $('#meName').textContent = state.me.display_name || state.me.username;
  $('#meRole').textContent = state.me.role + (state.me.bank_id ? ' - Bank #' + state.me.bank_id : '');
  clearLookups();

  const nav = $('#nav');
  nav.replaceChildren();
  let group = null;
  for (const p of PAGES.filter((x) => x.roles.includes(state.me.role))) {
    if (p.group !== group) { group = p.group; nav.append(h('h3', {}, group)); }
    nav.append(h('a', { href: '#/' + p.id, 'data-id': p.id, onclick: () => $('#side').classList.remove('open') }, p.title));
  }
  if (!location.hash || location.hash === '#/' || location.hash === '#') location.hash = '#/' + HOME[state.me.role];
  route();
}

async function route() {
  if (!state.me) return;
  const wanted = location.hash.replace(/^#\//, '');
  const page = PAGES.find((p) => p.id === wanted && p.roles.includes(state.me.role)) || PAGES.find((p) => p.id === HOME[state.me.role]);
  document.querySelectorAll('#nav a').forEach((a) => (a.dataset.id === page.id ? a.setAttribute('aria-current', 'page') : a.removeAttribute('aria-current')));
  document.title = page.title + ' - Blood Bank Network';

  const token = ++routeToken;
  const root = h('div', {});
  $('#view').replaceChildren(root);
  try { await page.render(root); }
  catch (e) { if (token === routeToken) root.append(h('p', { class: 'error pad' }, e.message)); }
  if (token === routeToken) window.scrollTo(0, 0);
}

window.addEventListener('hashchange', route);
$('#menuBtn').addEventListener('click', () => $('#side').classList.toggle('open'));
$('#logoutBtn').addEventListener('click', async () => {
  try { await api.post('/api/auth/logout'); } catch {  }
  state.me = null;
  location.hash = '';
  showAuth('login');
});

(async function boot() {
  try { state.me = await api.get('/api/auth/me'); showApp(); }
  catch { showAuth('login'); }
})();
