const $ = (sel, el = document) => el.querySelector(sel);

function h(tag, attrs = {}, ...kids) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs || {})) {
    if (v == null || v === false) continue;
    if (k === 'class') el.className = v;
    else if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
    else if (k === 'html') el.innerHTML = v;
    else if (v === true) el.setAttribute(k, '');
    else el.setAttribute(k, v);
  }
  for (const kid of kids.flat(Infinity)) {
    if (kid == null || kid === false) continue;
    el.append(kid.nodeType ? kid : document.createTextNode(kid));
  }
  return el;
}

const BLOOD_TYPES = ['A+', 'A-', 'B+', 'B-', 'AB+', 'AB-', 'O+', 'O-'];
const DAYS = ['Sat', 'Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri'];
const today = () => new Date().toLocaleDateString('en-CA');
const addDays = (n) => { const d = new Date(); d.setDate(d.getDate() + n); return d.toLocaleDateString('en-CA'); };
const opts = (list) => list.map((x) => ({ value: x, label: x }));
const TIMES = Array.from({ length: 19 }, (_, i) => { const m = 480 + i * 30; return String(Math.floor(m / 60)).padStart(2, '0') + ':' + String(m % 60).padStart(2, '0'); });

function toast(message, bad = false) {
  const t = h('div', { class: 'toast' + (bad ? ' bad' : '') }, message);
  $('#toasts').append(t);
  setTimeout(() => t.remove(), 4200);
}

function confirmBox(message, okLabel = 'Delete') {
  return new Promise((resolve) => {
    const dlg = h('dialog', { class: 'modal confirm' });
    dlg.append(h('div', { class: 'modal-form' },
      h('p', {}, message),
      h('div', { class: 'modal-actions' },
        h('button', { class: 'btn', onclick: () => dlg.close('no') }, 'Cancel'),
        h('button', { class: 'btn danger', onclick: () => dlg.close('yes') }, okLabel))));
    dlg.addEventListener('close', () => { dlg.remove(); resolve(dlg.returnValue === 'yes'); });
    document.body.append(dlg);
    dlg.showModal();
  });
}

let lookupCache = {};
const lookup = (name) => (lookupCache[name] ||= api.get('/api/lookups/' + name).then((r) => r.map((x) => ({ value: x.id, label: x.label }))));
const clearLookups = () => { lookupCache = {}; };
async function lookupLabel(name, id) {
  const found = (await lookup(name)).find((o) => String(o.value) === String(id));
  return found ? found.label : id;
}

function buildForm(fields, values = {}) {
  const grid = h('div', { class: 'form-grid' });
  const readers = {};
  const controls = {};

  for (const f of fields) {
    if (f.hidden) continue;
    const id = 'f_' + f.name + '_' + Math.random().toString(36).slice(2, 7);
    const initial = values[f.name] ?? f.default ?? '';
    let control;

    if (f.type === 'select') {
      control = h('select', { id, name: f.name, required: !!f.required });
      const fill = (options, selected) => {
        control.replaceChildren(h('option', { value: '' }, f.emptyLabel || (f.required ? 'Select...' : 'None')));
        for (const o of options) control.append(h('option', { value: o.value }, o.label));
        control.value = selected == null ? '' : String(selected);
      };
      if (f.optionsFor) {
        fill([], '');
        const refresh = async () => fill(await f.optionsFor(controls[f.dependsOn]?.value), '');
        queueMicrotask(() => { const dep = controls[f.dependsOn]; if (dep) { dep.addEventListener('change', refresh); refresh(); } });
      } else if (f.lookup) {
        fill([], initial);
        lookup(f.lookup).then((o) => fill(o, initial));
      } else fill(f.options || [], initial);
      readers[f.name] = () => control.value;
    } else if (f.type === 'textarea') {
      control = h('textarea', { id, name: f.name, rows: 3, required: !!f.required, placeholder: f.placeholder });
      control.value = initial;
      readers[f.name] = () => control.value.trim();
    } else if (f.type === 'days') {
      const chosen = String(initial).split(',').map((s) => s.trim());
      control = h('div', { class: 'days', id }, DAYS.map((d) =>
        h('label', {}, h('input', { type: 'checkbox', value: d, checked: chosen.includes(d) }), d)));
      readers[f.name] = () => [...control.querySelectorAll('input:checked')].map((i) => i.value).join(', ');
    } else {
      control = h('input', {
        id, name: f.name, type: f.type || 'text', required: !!f.required, min: f.min, max: f.max, step: f.step,
        placeholder: f.placeholder, autocomplete: f.type === 'password' ? 'new-password' : 'off', maxlength: f.maxlength
      });
      control.value = initial;
      readers[f.name] = () => control.value.trim();
    }
    controls[f.name] = control;
    grid.append(h('div', { class: 'field' + (f.full || f.type === 'textarea' || f.type === 'days' ? ' full' : '') },
      f.type === 'days' ? h('span', { class: 'label' }, f.label) : h('label', { for: id }, f.label + (f.required ? ' *' : '')),
      control, f.help ? h('span', { class: 'help' }, f.help) : null));
  }
  return { el: grid, values: () => Object.fromEntries(Object.entries(readers).map(([k, r]) => [k, r()])) };
}

function formModal({ title, fields, values = {}, submitLabel = 'Save', onSubmit }) {
  return new Promise((resolve) => {
    const dlg = h('dialog', { class: 'modal' });
    const form = buildForm(fields, values);
    const error = h('p', { class: 'form-error', role: 'alert' });
    const save = h('button', { class: 'btn primary', type: 'submit' }, submitLabel);
    const wrap = h('form', {
      class: 'modal-form',
      onsubmit: async (e) => {
        e.preventDefault();
        error.textContent = '';
        save.disabled = true;
        try { await onSubmit(form.values()); dlg.close('ok'); }
        catch (ex) { error.textContent = ex.message; save.disabled = false; }
      }
    }, h('h2', {}, title), form.el, error,
      h('div', { class: 'modal-actions' }, h('button', { class: 'btn', type: 'button', onclick: () => dlg.close('no') }, 'Cancel'), save));
    dlg.append(wrap);
    dlg.addEventListener('close', () => { dlg.remove(); resolve(dlg.returnValue === 'ok'); });
    document.body.append(dlg);
    dlg.showModal();
  });
}

const GOOD = ['available', 'passed', 'completed', 'working', 'active'];
const WARN = ['pending', 'scheduled', 'planned', 'under maintenance', 'unavailable'];
const BAD = ['failed', 'expired', 'cancelled', 'no-show', 'out of service'];
function chip(value) {
  const v = String(value ?? '').toLowerCase();
  return h('span', { class: 'chip ' + (GOOD.includes(v) ? 'good' : WARN.includes(v) ? 'warn' : BAD.includes(v) ? 'bad' : '') }, value ?? '');
}
const typeChip = (v) => h('span', { class: 'chip type' }, v);
const fmtNum = (v) => (v == null || v === '' ? '' : Number(v).toLocaleString());
const fmtMoney = (v) => (v == null || v === '' ? '' : Number(v).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
const bankLabel = (id) => (id == null ? '' : 'Bank #' + id);
const pretty = (key) => { const s = key.replace(/_/g, ' '); return s.charAt(0).toUpperCase() + s.slice(1); };

function dataTable({ columns, rows, actions = [], empty = 'Nothing to show yet.' }) {
  if (!rows.length) return h('p', { class: 'muted pad' }, empty);
  const cell = (c, row) => {
    const v = row[c.key];
    if (typeof c.fmt === 'function') return c.fmt(row);
    switch (c.fmt) {
      case 'money': return fmtMoney(v);
      case 'num': return fmtNum(v);
      case 'chip': return v == null ? '' : chip(v);
      case 'type': return v == null ? '' : typeChip(v);
      case 'bank': return bankLabel(v);
      default: return v == null ? '' : String(v);
    }
  };
  const isNum = (c) => c.num || c.fmt === 'money' || c.fmt === 'num';
  const head = h('tr', {}, columns.map((c) => h('th', { class: isNum(c) ? 'num' : '' }, c.label)), actions.length ? h('th', {}, '') : null);
  const body = rows.map((row) => h('tr', {},
    columns.map((c) => h('td', { class: isNum(c) ? 'num' : '' }, cell(c, row))),
    actions.length ? h('td', { class: 'actions' }, actions.filter((a) => !a.show || a.show(row)).map((a) =>
      h('button', { class: 'btn small ' + (a.cls || ''), onclick: () => a.run(row) }, a.label))) : null));
  return h('div', {}, h('div', { class: 'table-wrap' }, h('table', {}, h('thead', {}, head), h('tbody', {}, body))),
    h('div', { class: 'row-count' }, rows.length + (rows.length === 1 ? ' row' : ' rows')));
}

function autoTable(rows) {
  if (!rows.length) return h('p', { class: 'muted pad' }, 'No data for this report.');
  return dataTable({
    rows,
    columns: Object.keys(rows[0]).map((k) => ({
      key: k, label: pretty(k),
      fmt: (r) => (typeof r[k] === 'number' ? (/year|month|_id$|^id$|no$/i.test(k) ? String(r[k]) : fmtNum(r[k])) : r[k] ?? ''),
      num: typeof rows[0][k] === 'number'
    }))
  });
}

function pageHead(title, subtitle, ...actions) {
  return h('div', { class: 'page-head' },
    h('div', {}, h('h1', {}, title), subtitle ? h('p', {}, subtitle) : null),
    h('div', { class: 'head-actions' }, actions.flat()));
}

function downloadCsv(rows, filename) {
  if (!rows.length) return;
  const keys = Object.keys(rows[0]);
  const esc = (v) => '"' + String(v ?? '').replace(/"/g, '""') + '"';
  const csv = [keys.join(','), ...rows.map((r) => keys.map((k) => esc(r[k])).join(','))].join('\r\n');
  const a = h('a', { href: URL.createObjectURL(new Blob(['\ufeff' + csv], { type: 'text/csv' })), download: filename });
  document.body.append(a); a.click(); a.remove();
}
