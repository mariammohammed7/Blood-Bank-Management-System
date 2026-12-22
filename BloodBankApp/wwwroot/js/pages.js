const state = { me: null };
const is = (...roles) => roles.includes(state.me.role);
const lowerKeys = (row) => Object.fromEntries(Object.entries(row).map(([k, v]) => [k.toLowerCase(), v]));

async function crud(cfg, root) {
  const filters = {};
  const bar = h('div', { class: 'filters' });
  const holder = h('div', { class: 'panel' });
  const buttons = [...(cfg.headerButtons ? cfg.headerButtons(() => reload()) : [])];
  if (cfg.create) buttons.push(h('button', { class: 'btn primary', onclick: create }, cfg.createLabel || 'Add ' + cfg.noun));
  root.append(pageHead(cfg.title, cfg.subtitle, buttons), bar, holder);

  for (const f of cfg.filters || []) {
    let control;
    if (f.type === 'text') {
      control = h('input', { type: 'search', placeholder: f.placeholder || 'Search...' });
      let timer;
      control.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(() => { filters[f.name] = control.value.trim(); reload(); }, 300); });
    } else {
      control = h('select', {}, h('option', { value: '' }, 'All'));
      const fill = (o) => o.forEach((x) => control.append(h('option', { value: x.value }, x.label)));
      f.lookup ? lookup(f.lookup).then(fill) : fill(f.options || []);
      control.addEventListener('change', () => { filters[f.name] = control.value; reload(); });
    }
    bar.append(h('div', { class: 'field' }, h('label', {}, f.label), control));
  }

  const rowActions = (cfg.actions || []).map((a) => ({
    ...a, run: async (row) => { try { await a.run(row, reload); } catch (e) { toast(e.message, true); } }
  }));
  if (cfg.edit) rowActions.push({ label: 'Edit', show: cfg.canEdit, run: edit });
  if (cfg.del) rowActions.push({ label: 'Delete', cls: 'danger', show: cfg.canDelete, run: del });

  async function reload() {
    holder.replaceChildren(h('p', { class: 'muted pad' }, 'Loading...'));
    try {
      const rows = (await api.get(cfg.url + toQuery(filters))).map(lowerKeys);
      holder.replaceChildren(dataTable({ columns: cfg.columns, rows, actions: rowActions, empty: cfg.empty }));
    } catch (e) { holder.replaceChildren(h('p', { class: 'error pad' }, e.message)); }
  }
  async function create() {
    const ok = await formModal({
      title: 'New ' + cfg.noun, fields: cfg.fields, values: cfg.defaults ? cfg.defaults() : {}, submitLabel: 'Create',
      onSubmit: (v) => api.post(cfg.create, cfg.prepare ? cfg.prepare(v) : v)
    });
    if (ok) { clearLookups(); toast(cap(cfg.noun) + ' created.'); reload(); }
  }
  async function edit(row) {
    const ok = await formModal({
      title: 'Edit ' + cfg.noun, fields: cfg.fields, values: row,
      onSubmit: (v) => api.put(cfg.edit(row), cfg.prepare ? cfg.prepare(v) : v)
    });
    if (ok) { clearLookups(); toast(cap(cfg.noun) + ' saved.'); reload(); }
  }
  async function del(row) {
    if (!(await confirmBox(cfg.deleteMessage ? cfg.deleteMessage(row) : `Delete this ${cfg.noun}?`))) return;
    try { await api.del(cfg.del(row)); clearLookups(); toast(cap(cfg.noun) + ' deleted.'); reload(); }
    catch (e) { toast(e.message, true); }
  }
  await reload();
}
const cap = (s) => s.charAt(0).toUpperCase() + s.slice(1);
const bankFilter = () => (is('Admin') ? [{ name: 'bank', label: 'Blood bank', lookup: 'banks' }] : []);
const bankCol = { key: 'bank_id', label: 'Blood bank', fmt: 'bank' };
const myBank = () => state.me.bank_id ?? '';

const BAG_PATH = 'M18 14h28c8 3 12 10 12 20v40c0 9-6 16-14 16H20c-8 0-14-7-14-16V34c0-10 4-17 12-20z';
function bagSvg(ratio, low) {
  const full = 76, fill = Math.round(Math.max(0, Math.min(1, ratio)) * full), cid = 'c' + Math.random().toString(36).slice(2, 8);
  return `<svg viewBox="0 0 64 96" role="img" aria-hidden="true"><defs><clipPath id="${cid}"><path d="${BAG_PATH}"/></clipPath></defs>
    <rect x="0" y="${90 - fill}" width="64" height="${fill}" fill="#8c1a34" clip-path="url(#${cid})"/>
    <path d="M6 58h8M6 44h8M6 72h8" stroke="#13262e" stroke-opacity=".35" stroke-width="1.5" clip-path="url(#${cid})"/>
    <path d="${BAG_PATH}" fill="none" stroke="${low ? '#b26b00' : '#13262e'}" stroke-width="2.5" ${fill === 0 ? 'stroke-dasharray="4 3"' : ''}/>
    <path d="M32 2v12" stroke="#13262e" stroke-width="3" stroke-linecap="round"/></svg>`;
}

async function dashboardPage(root) {
  const holder = h('div', {});
  const select = is('Admin') ? h('select', { 'aria-label': 'Blood bank' }, h('option', { value: '' }, 'Whole network')) : null;
  if (select) { lookup('banks').then((o) => o.forEach((x) => select.append(h('option', { value: x.value }, x.label)))); select.addEventListener('change', load); }
  root.append(pageHead(is('Admin') ? 'Network overview' : 'Bank overview',
    is('Admin') ? 'Usable stock and what needs attention across the blood banks.' : 'Usable stock and what needs attention at your blood bank.',
    select), holder);
  load();

  async function load() {
    try {
      const d = await api.get('/api/dashboard' + toQuery({ bank: select ? select.value : '' }));
      const max = Math.max(1, ...d.stock.map((s) => s.volume_ml));
      const o = d.overview;
      const attn = (label, key, suffix = '') => h('div', { class: o[key] > 0 ? 'attn' : '' }, h('dt', {}, label), h('dd', {}, fmtNum(o[key]) + suffix));
      const plain = (label, key, suffix = '') => h('div', {}, h('dt', {}, label), h('dd', {}, fmtNum(o[key]) + suffix));
      holder.replaceChildren(
        h('h2', { class: 'section-title' }, 'Usable blood on the shelf'),
        h('div', { class: 'panel' },
          h('div', { class: 'shelf' }, d.stock.map((s) => h('div', { class: 'bag' + (s.volume_ml < 1000 ? ' low' : '') },
            h('div', { html: bagSvg(s.volume_ml / max, s.volume_ml < 1000) }),
            h('div', { class: 't' }, s.blood_type),
            h('div', { class: 'v' }, fmtNum(s.volume_ml) + ' ml'),
            h('div', { class: 'v' }, s.bags + (s.bags === 1 ? ' bag' : ' bags'))))),
          h('p', { class: 'shelf-note' }, 'Passed, available and not expired. Fill is relative to the fullest blood type; an amber outline means under 1,000 ml.')),
        h('h2', { class: 'section-title' }, 'At a glance'),
        h('dl', { class: 'panel glance' },
          plain('Usable bags', 'available_bags'), plain('Usable volume', 'available_volume_ml', ' ml'),
          attn('Bags waiting for a lab test', 'bags_awaiting_test'), attn('Bags expiring within 7 days', 'bags_expiring_in_7_days'),
          attn('Open hospital requests', 'open_requests'), plain('Scheduled donor appointments', 'scheduled_appointments'),
          plain('Active campaigns', 'active_campaigns'), attn('Machines not working', 'machines_not_working'),
          attn('Supplies running low', 'low_stock_supplies'), plain('Donors', 'donors'),
          plain('Patients', 'patients'), plain('Hospitals', 'hospitals'),
          plain('Managers', 'managers'), plain('Employees', 'employees'), plain('Doctors', 'doctors')));
    } catch (e) { holder.replaceChildren(h('p', { class: 'error pad' }, e.message)); }
  }
}
function bagFields() {
  return [
    { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true, default: myBank() },
    { name: 'donor_id', label: 'Donor number', type: 'number', min: 1, required: true, help: 'Must exist in the donor appointment records.' },
    { name: 'blood_type', label: 'Blood type', type: 'select', options: opts(BLOOD_TYPES), required: true },
    { name: 'volume', label: 'Volume (ml)', type: 'number', min: 50, max: 1000, required: true, default: 450 },
    { name: 'receive_date', label: 'Received on', type: 'date', required: true, default: today() },
    { name: 'expiry_date', label: 'Expires on', type: 'date', required: true, default: addDays(42) },
    { name: 'testing', label: 'Lab test', type: 'select', options: opts(['Pending', 'Passed', 'Failed']), required: true, default: 'Pending' },
    { name: 'availability', label: 'Availability', type: 'select', options: opts(['Available', 'Unavailable', 'Used', 'Expired']), required: true, default: 'Unavailable' },
    { name: 'cost', label: 'Cost', type: 'number', min: 0, step: '0.01', required: true, default: 0 }
  ];
}
const setTesting = (row, reload) => formModal({
  title: `Lab result for bag #${row.bag_id} (${row.blood_type})`,
  fields: [{ name: 'testing', label: 'Result', type: 'select', options: opts(['Passed', 'Failed', 'Pending']), required: true }],
  onSubmit: (v) => api.put(`/api/bags/${row.bag_id}/testing`, v)
}).then((ok) => { if (ok) { toast('Test result saved.'); reload(); } });

function bagsPage(root) {
  const write = is('Admin', 'Employee');
  return crud({
    title: 'Blood bags', noun: 'blood bag', url: '/api/bags',
    subtitle: 'Only bags that have Passed their test, are Available and have not expired can be used for requests.',
    filters: [...bankFilter(), { name: 'type', label: 'Blood type', options: opts(BLOOD_TYPES) },
      { name: 'availability', label: 'Availability', options: opts(['Available', 'Unavailable', 'Used', 'Expired']) },
      { name: 'testing', label: 'Lab test', options: opts(['Pending', 'Passed', 'Failed']) }],
    columns: [{ key: 'bag_id', label: 'Bag' }, bankCol, { key: 'blood_type', label: 'Type', fmt: 'type' },
      { key: 'donor_name', label: 'Donor', fmt: (r) => `${r.donor_name || 'Unknown'} (#${r.donor_id})` },
      { key: 'volume', label: 'Volume (ml)', fmt: 'num' }, { key: 'receive_date', label: 'Received' },
      { key: 'expiry_date', label: 'Expires', fmt: (r) => `${r.expiry_date} (${r.days_to_expiry < 0 ? 'expired' : r.days_to_expiry + ' d'})` },
      { key: 'testing', label: 'Lab test', fmt: 'chip' }, { key: 'availability', label: 'Availability', fmt: 'chip' },
      { key: 'cost', label: 'Cost', fmt: 'money' }],
    fields: bagFields(), create: write ? '/api/bags' : null, edit: write ? (r) => '/api/bags/' + r.bag_id : null,
    del: is('Admin') ? (r) => '/api/bags/' + r.bag_id : null,
    actions: is('Doctor') ? [{ label: 'Lab result', run: setTesting }] : [],
    headerButtons: (reload) => write ? [h('button', { class: 'btn', onclick: async () => {
      const r = await api.post('/api/bags/expire'); toast(r.updated + ' expired bag(s) flagged.'); reload();
    } }, 'Flag expired bags')] : []
  }, root);
}

function testsPage(root) {
  return crud({
    title: 'Lab tests to do', noun: 'bag', url: '/api/bags/pending-tests',
    subtitle: 'Bags waiting for a result, oldest first. Passed bags become Available; failed bags stay Unavailable.',
    empty: 'No bags are waiting for a test.',
    columns: [{ key: 'bag_id', label: 'Bag' }, bankCol, { key: 'blood_type', label: 'Type', fmt: 'type' },
      { key: 'donor_id', label: 'Donor #' }, { key: 'volume', label: 'Volume (ml)', fmt: 'num' },
      { key: 'receive_date', label: 'Received' }, { key: 'expiry_date', label: 'Expires' }],
    actions: [
      { label: 'Passed', run: (r, reload) => api.put(`/api/bags/${r.bag_id}/testing`, { testing: 'Passed' }).then(() => { toast('Bag passed.'); reload(); }) },
      { label: 'Failed', cls: 'danger', run: (r, reload) => api.put(`/api/bags/${r.bag_id}/testing`, { testing: 'Failed' }).then(() => { toast('Bag marked failed.'); reload(); }) }
    ]
  }, root);
}

const timeField = (name = 'appointment_time') => ({ name, label: 'Time', type: 'select', options: opts(TIMES), required: true });
function appointmentsPage(root) {
  const write = is('Admin', 'Employee');
  const scheduled = (r) => r.status === 'Scheduled';
  const url = (r, tail) => `/api/appointments/${r.donor_id}/${r.appointment_id}/${tail}`;
  const setStatus = (status) => (r, reload) => confirmBox(`Mark this appointment as ${status}?`, 'Yes').then(async (ok) => {
    if (ok) { await api.put(url(r, 'status'), { status }); toast('Appointment updated.'); reload(); }
  });
  return crud({
    title: 'Donor appointments', noun: 'appointment', url: '/api/appointments',
    subtitle: 'Completing an appointment records the donation and creates its blood bag, waiting for a lab test.',
    filters: [...bankFilter(), { name: 'status', label: 'Status', options: opts(['Scheduled', 'Completed', 'Cancelled', 'No-Show']) },
      { name: 'date', label: 'Date', type: 'text', placeholder: 'yyyy-mm-dd' }],
    columns: [{ key: 'donor_name', label: 'Donor', fmt: (r) => `${r.donor_name} (#${r.donor_id})` }, { key: 'blood_type', label: 'Type', fmt: 'type' },
      bankCol, { key: 'appointment_date', label: 'Date' }, { key: 'appointment_time', label: 'Time' },
      { key: 'status', label: 'Status', fmt: 'chip' }, { key: 'phones', label: 'Phone' }, { key: 'email', label: 'Email' }],
    del: is('Admin') ? (r) => `/api/appointments/${r.donor_id}/${r.appointment_id}` : null,
    actions: write ? [
      { label: 'Complete', show: scheduled, run: (r, reload) => formModal({
        title: 'Record the donation', submitLabel: 'Complete',
        fields: [{ name: 'volume', label: 'Volume collected (ml)', type: 'number', min: 50, max: 1000, required: true, default: 450 },
          { name: 'cost', label: 'Cost of the bag', type: 'number', min: 0, step: '0.01', required: true, default: 0 }],
        onSubmit: (v) => api.put(url(r, 'status'), { status: 'Completed', ...v })
      }).then((ok) => { if (ok) { toast('Donation recorded; blood bag created.'); reload(); } }) },
      { label: 'Move', show: scheduled, run: (r, reload) => formModal({
        title: 'Move appointment', fields: [{ name: 'appointment_date', label: 'Date', type: 'date', required: true, min: today(), default: r.appointment_date }, timeField()],
        onSubmit: (v) => api.put(url(r, 'reschedule'), v)
      }).then((ok) => { if (ok) { toast('Appointment moved.'); reload(); } }) },
      { label: 'No-show', show: scheduled, run: setStatus('No-Show') },
      { label: 'Cancel', cls: 'danger', show: scheduled, run: setStatus('Cancelled') }] : []
  }, root);
}

function requestsPage(root) {
  return crud({
    title: 'Hospital requests', noun: 'request', url: '/api/requests',
    subtitle: 'Fulfilling a request marks the soonest-expiring matching bags as Used and closes the request.',
    empty: 'No open requests.',
    filters: [...bankFilter(), { name: 'hospital', label: 'Hospital', lookup: 'hospitals' }, { name: 'type', label: 'Blood type', options: opts(BLOOD_TYPES) }],
    columns: [{ key: 'request_id', label: 'Request' }, { key: 'hospital_name', label: 'Hospital' }, bankCol,
      { key: 'blood_type', label: 'Type', fmt: 'type' }, { key: 'volume', label: 'Requested (ml)', fmt: 'num' },
      { key: 'available_volume_ml', label: 'In stock (ml)', fmt: 'num' },
      { key: 'can_fulfill', label: 'Stock', fmt: (r) => r.can_fulfill ? chip('Available') : h('span', { class: 'chip bad' }, `Short by ${fmtNum(r.volume - r.available_volume_ml)} ml`) }],
    actions: [
      { label: 'Fulfil', show: (r) => r.can_fulfill, run: (r, reload) => confirmBox(`Use ${fmtNum(r.volume)} ml of ${r.blood_type} for ${r.hospital_name} and close the request?`, 'Fulfil')
          .then(async (ok) => { if (ok) { await api.post(`/api/requests/${r.request_id}/fulfill`); toast('Request fulfilled.'); reload(); } }) },
      { label: 'Decline', cls: 'danger', run: (r, reload) => confirmBox('Decline and remove this request?', 'Decline')
          .then(async (ok) => { if (ok) { await api.del('/api/requests/' + r.request_id); toast('Request removed.'); reload(); } }) }
    ]
  }, root);
}

const phonesField = { name: 'phones', label: 'Phone numbers', required: true, help: 'Separate several numbers with commas.', maxlength: 120 };
function patientsPage(root) {
  return crud({
    title: 'Patients', noun: 'patient', url: '/api/patients',
    filters: [...bankFilter(), { name: 'search', label: 'Search', type: 'text', placeholder: 'Name or email' }],
    columns: [{ key: 'patient_id', label: 'ID' }, { key: 'full_name', label: 'Name' }, { key: 'gender', label: 'Gender' },
      { key: 'date_of_birth', label: 'Born' }, { key: 'weight', label: 'Weight (kg)' }, { key: 'bloodbank_id', label: 'Blood bank', fmt: (r) => bankLabel(r.bloodbank_id) },
      { key: 'phones', label: 'Phone' }, { key: 'email', label: 'Email' }, { key: 'allergy_test', label: 'Allergy test' }],
    fields: [
      { name: 'f_name', label: 'First name', required: true }, { name: 'm_name', label: 'Middle name', required: true },
      { name: 'l_name', label: 'Last name', required: true }, { name: 'gender', label: 'Gender', type: 'select', options: opts(['Male', 'Female']), required: true },
      { name: 'date_of_birth', label: 'Date of birth', type: 'date', required: true, max: today() },
      { name: 'weight', label: 'Weight (kg)', type: 'number', min: 1, max: 400, step: '0.1', required: true },
      { name: 'email', label: 'Email', type: 'email', required: true }, phonesField,
      { name: 'city', label: 'City', required: true }, { name: 'area', label: 'Area', required: true },
      { name: 'zip_code', label: 'Zip code', required: true },
      { name: 'bloodbank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true, default: myBank() },
      { name: 'allergy_test', label: 'Allergy test notes', type: 'textarea' }],
    create: '/api/patients', edit: (r) => '/api/patients/' + r.patient_id,
    del: is('Admin', 'Employee') ? (r) => '/api/patients/' + r.patient_id : null
  }, root);
}

function staffPage(root, kind, noun, hasJob, link) {
  const personal = [
    { name: 'f_name', label: 'First name', required: true }, { name: 'm_name', label: 'Middle name', required: true },
    { name: 'l_name', label: 'Last name', required: true }, { name: 'gender', label: 'Gender', type: 'select', options: opts(['Male', 'Female']), required: true },
    { name: 'date_of_birth', label: 'Date of birth', type: 'date', required: true, max: addDays(-365 * 18) },
    { name: 'email', label: 'Email', type: 'email', required: true }, phonesField,
    { name: 'city', label: 'City', required: true }, { name: 'area', label: 'Area', required: true }, { name: 'zip_code', label: 'Zip code', required: true },
    { name: 'salary', label: 'Monthly salary', type: 'number', min: 0, step: '0.01', required: true },
    { name: 'experience_years', label: 'Years of experience', type: 'number', min: 0, max: 60, required: true },
    { name: 'working_hours', label: 'Working hours per week', type: 'number', min: 0, max: 80, required: true }];
  if (hasJob) personal.push({ name: 'job_title', label: 'Job title', required: true });
  personal.push(link === 'manager_id'
    ? { name: 'manager_id', label: 'Reports to manager', type: 'select', lookup: 'managers', required: true }
    : { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true });
  personal.push({ name: 'working_days', label: 'Working days', type: 'days' });
  return crud({
    title: cap(noun) + 's', noun, url: '/api/staff/' + kind,
    subtitle: 'Deleting a person also removes their login account.',
    filters: [...bankFilter(), { name: 'search', label: 'Search', type: 'text', placeholder: 'Name or email' }],
    columns: [{ key: 'id', label: 'ID' }, { key: 'full_name', label: 'Name' }, ...(hasJob ? [{ key: 'job_title', label: 'Job title' }] : []),
      bankCol, { key: 'phones', label: 'Phone' }, { key: 'email', label: 'Email' }, { key: 'salary', label: 'Salary', fmt: 'money' },
      { key: 'experience_years', label: 'Experience (yrs)', fmt: 'num' }, { key: 'working_hours', label: 'Hours/week', fmt: 'num' },
      { key: 'working_days', label: 'Days' }],
    fields: personal, create: '/api/staff/' + kind, edit: (r) => `/api/staff/${kind}/${r.id}`, del: (r) => `/api/staff/${kind}/${r.id}`,
    deleteMessage: (r) => `Delete ${r.full_name}? Their login account is removed too.`
  }, root);
}

function banksPage(root) {
  return crud({
    title: 'Blood banks', noun: 'blood bank', url: '/api/banks',
    columns: [{ key: 'id', label: 'Bank', fmt: (r) => bankLabel(r.id) }, { key: 'email', label: 'Email' }, { key: 'phones', label: 'Phone' },
      { key: 'branches', label: 'Branches', fmt: 'num' }, { key: 'managers', label: 'Managers', fmt: 'num' }, { key: 'available_bags', label: 'Available bags', fmt: 'num' }],
    fields: [{ name: 'email', label: 'Email', type: 'email', required: true, full: true }, { ...phonesField, full: true }],
    create: '/api/banks', edit: (r) => '/api/banks/' + r.id, del: (r) => '/api/banks/' + r.id,
    deleteMessage: (r) => `Delete ${bankLabel(r.id)}? This only works if no staff, bags or other records use it.`
  }, root);
}
function branchesPage(root) {
  return crud({
    title: 'Branches', noun: 'branch', url: '/api/branches', filters: bankFilter(),
    subtitle: 'Each blood bank can have several branches with their locations and the areas they serve.',
    columns: [{ key: 'bloodbank_id', label: 'Blood bank', fmt: (r) => bankLabel(r.bloodbank_id) }, { key: 'branch_no', label: 'Branch' },
      { key: 'locations', label: 'Locations' }, { key: 'service_areas', label: 'Service areas' }],
    fields: [{ name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true, full: true },
      { name: 'locations', label: 'Locations', type: 'textarea', required: true, help: 'One per line, or separated by semicolons.' },
      { name: 'service_areas', label: 'Service areas', type: 'textarea', help: 'One per line, or separated by semicolons.' }],
    create: '/api/branches', del: (r) => `/api/branches/${r.bloodbank_id}/${r.branch_no}`
  }, root);
}

const addressFields = [{ name: 'city', label: 'City', required: true }, { name: 'area', label: 'Area', required: true }, { name: 'zip_code', label: 'Zip code', required: true }];
function hospitalsPage(root) {
  const admin = is('Admin');
  return crud({
    title: 'Hospitals', noun: 'hospital', url: '/api/hospitals',
    filters: [{ name: 'search', label: 'Search', type: 'text', placeholder: 'Name or city' }],
    columns: [{ key: 'id', label: 'ID' }, { key: 'hospital_name', label: 'Hospital' }, { key: 'city', label: 'City' }, { key: 'area', label: 'Area' },
      { key: 'phones', label: 'Phone' }, { key: 'email', label: 'Email' }, { key: 'open_requests', label: 'Open requests', fmt: 'num' }],
    fields: [{ name: 'hospital_name', label: 'Hospital name', required: true, full: true }, { name: 'email', label: 'Email', type: 'email', required: true }, phonesField, ...addressFields],
    create: admin ? '/api/hospitals' : null, edit: admin ? (r) => '/api/hospitals/' + r.id : null, del: admin ? (r) => '/api/hospitals/' + r.id : null,
    deleteMessage: (r) => `Delete ${r.hospital_name}? Its login account is removed too. This fails while it still has requests.`
  }, root);
}
function suppliersPage(root) {
  const admin = is('Admin');
  return crud({
    title: 'Suppliers', noun: 'supplier', url: '/api/suppliers',
    filters: [{ name: 'search', label: 'Search', type: 'text', placeholder: 'Name or city' }],
    columns: [{ key: 'id', label: 'ID' }, { key: 'supplier_name', label: 'Supplier' }, { key: 'city', label: 'City' }, { key: 'area', label: 'Area' },
      { key: 'phones', label: 'Phone' }, { key: 'email', label: 'Email' }, { key: 'items_supplied', label: 'Items supplied', fmt: 'num' }],
    fields: [{ name: 'supplier_name', label: 'Supplier name', required: true, full: true }, { name: 'email', label: 'Email', type: 'email', required: true }, phonesField, ...addressFields],
    create: admin ? '/api/suppliers' : null, edit: admin ? (r) => '/api/suppliers/' + r.id : null, del: admin ? (r) => '/api/suppliers/' + r.id : null,
    deleteMessage: (r) => `Delete ${r.supplier_name}? All ${r.items_supplied} medical supply item(s) from this supplier are deleted with it.`
  }, root);
}

function suppliesPage(root) {
  return crud({
    title: 'Medical supplies', noun: 'supply item', url: '/api/supplies',
    filters: [...bankFilter(), { name: 'category', label: 'Category', lookup: 'categories' }, { name: 'search', label: 'Search', type: 'text', placeholder: 'Item name' }],
    columns: [{ key: 'supplies_name', label: 'Item' }, { key: 'category', label: 'Category' }, bankCol, { key: 'quantity', label: 'In stock', fmt: 'num' },
      { key: 'cost', label: 'Unit cost', fmt: 'money' }, { key: 'expiry_date', label: 'Expires', fmt: (r) => `${r.expiry_date} (${r.days_to_expiry < 0 ? 'expired' : r.days_to_expiry + ' d'})` },
      { key: 'supplier_name', label: 'Supplier' }],
    fields: [{ name: 'supplies_name', label: 'Item name', required: true }, { name: 'category', label: 'Category', required: true },
      { name: 'supplier_id', label: 'Supplier', type: 'select', lookup: 'suppliers', required: true },
      { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true, default: myBank() },
      { name: 'quantity', label: 'Quantity', type: 'number', min: 0, required: true }, { name: 'cost', label: 'Unit cost', type: 'number', min: 0, step: '0.01', required: true },
      { name: 'expiry_date', label: 'Expiry date', type: 'date', required: true },
      { name: 'email', label: 'Contact email', type: 'email', required: true, help: 'Must be different for every item.' }, ...addressFields],
    create: '/api/supplies', edit: (r) => '/api/supplies/' + r.id, del: is('Admin') ? (r) => '/api/supplies/' + r.id : null,
    actions: [{ label: 'Restock', run: (r, reload) => formModal({
      title: `Restock ${r.supplies_name}`, submitLabel: 'Add to stock',
      fields: [{ name: 'qty', label: 'Units received', type: 'number', min: 1, required: true }],
      onSubmit: (v) => api.put(`/api/supplies/${r.id}/restock`, v)
    }).then((ok) => { if (ok) { toast('Stock updated.'); reload(); } }) }]
  }, root);
}
const MACHINE_STATUS = ['Working', 'Under Maintenance', 'Out of service'];
function machinesPage(root) {
  const admin = is('Admin');
  return crud({
    title: 'Machines', noun: 'machine', url: '/api/machines',
    subtitle: 'End of life is the purchase date plus the life cycle, read as years.',
    filters: [...bankFilter(), { name: 'status', label: 'Status', options: opts(MACHINE_STATUS) }],
    columns: [{ key: 'id', label: 'ID' }, { key: 'machine_name', label: 'Machine' }, { key: 'model', label: 'Model' }, bankCol,
      { key: 'purchase_date', label: 'Bought' }, { key: 'purchase_cost', label: 'Cost', fmt: 'money' },
      { key: 'life_cycle', label: 'Life cycle (yrs)' }, { key: 'end_of_life', label: 'End of life' }, { key: 'status', label: 'Status', fmt: 'chip' }],
    fields: [{ name: 'machine_name', label: 'Machine name', required: true }, { name: 'model', label: 'Model' },
      { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true }, { name: 'status', label: 'Status', type: 'select', options: opts(MACHINE_STATUS), required: true, default: 'Working' },
      { name: 'purchase_date', label: 'Purchase date', type: 'date', required: true, max: today() },
      { name: 'purchase_cost', label: 'Purchase cost', type: 'number', min: 0, step: '0.01', required: true },
      { name: 'life_cycle', label: 'Life cycle (years)', type: 'number', min: 1, max: 50, required: true }],
    create: admin ? '/api/machines' : null, edit: admin ? (r) => '/api/machines/' + r.id : null, del: admin ? (r) => '/api/machines/' + r.id : null,
    actions: [{ label: 'Set status', run: (r, reload) => formModal({
      title: `Status of ${r.machine_name}`,
      fields: [{ name: 'status', label: 'Status', type: 'select', options: opts(MACHINE_STATUS), required: true, default: r.status }],
      onSubmit: (v) => api.put(`/api/machines/${r.id}/status`, v)
    }).then((ok) => { if (ok) { toast('Status updated.'); reload(); } }) }]
  }, root);
}
function campaignsPage(root) {
  const admin = is('Admin');
  return crud({
    title: 'Campaigns', noun: 'campaign', url: '/api/campaigns',
    filters: [...bankFilter(), { name: 'state', label: 'State', options: opts(['Planned', 'Active', 'Completed', 'Cancelled']) }],
    columns: [{ key: 'campaign_name', label: 'Campaign' }, bankCol, { key: 'start_date', label: 'Starts' }, { key: 'end_date', label: 'Ends' },
      { key: 'target_location', label: 'Target location' }, { key: 'budget', label: 'Budget', fmt: 'money' }, { key: 'state', label: 'State', fmt: 'chip' }],
    fields: [{ name: 'campaign_name', label: 'Campaign name', required: true, full: true },
      { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true },
      { name: 'state', label: 'State', type: 'select', options: opts(['Planned', 'Active', 'Completed', 'Cancelled']), required: true, default: 'Planned' },
      { name: 'start_date', label: 'Starts', type: 'date', required: true, default: today() }, { name: 'end_date', label: 'Ends', type: 'date', required: true, default: addDays(14) },
      { name: 'target_location', label: 'Target location', required: true }, { name: 'budget', label: 'Budget', type: 'number', min: 0, step: '0.01', required: true }],
    create: admin ? '/api/campaigns' : null, edit: admin ? (r) => '/api/campaigns/' + r.id : null, del: admin ? (r) => '/api/campaigns/' + r.id : null,
    headerButtons: (reload) => admin ? [h('button', { class: 'btn', onclick: async () => {
      const r = await api.post('/api/campaigns/refresh'); toast('States refreshed from the dates.'); reload();
    } }, 'Refresh states from dates')] : []
  }, root);
}

function accountsPage(root) {
  return crud({
    title: 'Accounts', noun: 'account', url: '/api/accounts',
    subtitle: 'Every login belongs to one person or organisation. Create more admins here; donors and hospitals can also sign themselves up.',
    columns: [{ key: 'username', label: 'Username' }, { key: 'role', label: 'Role' }, { key: 'linked_to', label: 'Linked to' },
      { key: 'is_active', label: 'Status', fmt: (r) => chip(r.is_active ? 'Active' : 'Disabled') }, { key: 'created_at', label: 'Created' }],
    fields: [{ name: 'username', label: 'Username', required: true }, { name: 'password', label: 'Password', type: 'password', required: true, help: 'At least 8 characters with a letter and a digit.' },
      { name: 'role', label: 'Role', type: 'select', options: opts(['Admin', 'Employee', 'Doctor', 'Hospital', 'Donor']), required: true },
      { name: 'linked_id', label: 'Linked person', type: 'select', required: true, dependsOn: 'role',
        optionsFor: async (role) => role ? (await api.get('/api/accounts/linkable/' + role)).map((x) => ({ value: x.id, label: x.label })) : [],
        help: 'Only people without an account are listed.' }],
    create: '/api/accounts', createLabel: 'New account', del: (r) => '/api/accounts/' + r.account_id,
    deleteMessage: (r) => `Delete the account "${r.username}"?`,
    actions: [{ label: 'Disable / enable', run: async (r, reload) => { await api.put(`/api/accounts/${r.account_id}/active`, { active: !r.is_active }); toast('Account updated.'); reload(); } }]
  }, root);
}
function financialsPage(root) {
  return crud({
    title: 'Monthly financial records', noun: 'record', url: '/api/financials',
    subtitle: 'Figures are calculated from salaries, blood bag costs, campaign budgets and machine purchases of the month.',
    filters: [...bankFilter(), { name: 'year', label: 'Year', type: 'text', placeholder: '2026' }],
    columns: [bankCol, { key: 'report_year', label: 'Year' }, { key: 'report_month', label: 'Month' },
      { key: 'monthly_salaries', label: 'Salaries', fmt: 'money' }, { key: 'blood_bag_value', label: 'Blood bag value', fmt: 'money' },
      { key: 'campaign_budgets', label: 'Campaigns', fmt: 'money' }, { key: 'machine_purchases', label: 'Machines', fmt: 'money' },
      { key: 'total_outlays', label: 'Total outlays', fmt: 'money' }],
    fields: [{ name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true },
      { name: 'report_month', label: 'Month (1-12)', type: 'number', min: 1, max: 12, required: true, default: new Date().getMonth() + 1 },
      { name: 'report_year', label: 'Year', type: 'number', min: 2000, max: 2100, required: true, default: new Date().getFullYear() }],
    create: '/api/financials', createLabel: 'Add monthly record', del: (r) => '/api/financials/' + r.id
  }, root);
}

// ======================= REPORTS (admin) =======================
const REPORTS = [
  { g: 'Statistical', id: 'donations-by-month', t: 'Donations by month', d: 'Bags collected, volume and value per month.', p: ['bank'] },
  { g: 'Statistical', id: 'stock-by-bank-type', t: 'Stock by bank and blood type', d: 'Usable bags and volume for every blood bank and type.', p: ['bank'] },
  { g: 'Statistical', id: 'bag-status', t: 'Bag status breakdown', d: 'How many bags are in each test and availability state.', p: ['bank'] },
  { g: 'Statistical', id: 'appointments-by-status', t: 'Appointments by status', d: 'Scheduled, completed, cancelled and no-show appointments.', p: ['bank'] },
  { g: 'Statistical', id: 'top-donors', t: 'Top donors', d: 'The ten donors who gave the most blood.', p: ['bank'] },
  { g: 'Statistical', id: 'requests-by-hospital', t: 'Requests by hospital', d: 'How much blood each hospital is asking for.', p: ['bank'] },
  { g: 'Statistical', id: 'demand-vs-supply', t: 'Demand versus supply', d: 'Requested volume against usable volume for each blood type.', p: ['bank'] },
  { g: 'Detailed', id: 'expiring-bags', t: 'Bags about to expire', d: 'Available bags that expire soon.', p: ['bank', 'days'] },
  { g: 'Detailed', id: 'unmet-requests', t: 'Requests that cannot be covered', d: 'Open requests larger than the usable stock, with the shortfall.', p: ['bank'] },
  { g: 'Detailed', id: 'low-stock-supplies', t: 'Supplies running low', d: 'Medical supplies below a quantity.', p: ['bank', 'threshold'] },
  { g: 'Detailed', id: 'expiring-supplies', t: 'Supplies about to expire', d: 'Medical supplies that expire soon.', p: ['bank', 'days'] },
  { g: 'Detailed', id: 'machines-by-status', t: 'Machines by status', d: 'Machine counts and purchase cost per bank and status.', p: ['bank'] },
  { g: 'Detailed', id: 'campaigns-by-bank', t: 'Campaigns by bank', d: 'Campaign counts and budgets.', p: ['bank'] },
  { g: 'Detailed', id: 'staff-cost', t: 'Staff head-count and salary bill', d: 'People and monthly salaries per bank and staff group.', p: ['bank'] },
  { g: 'Managerial', id: 'network-overview', t: 'Network overview', d: 'One row per blood bank with the main indicators side by side.', p: [] },
  { g: 'Managerial', id: 'financial-summary', t: 'Monthly financial summary', d: 'Outlays per bank for a chosen month.', p: ['bank', 'month', 'year'] }
];
async function reportsPage(root) {
  root.append(pageHead('Reports', 'Statistical, detailed and managerial reports. Export to CSV or print any result.'));
  const list = h('div', { class: 'panel report-list' });
  const body = h('div', { class: 'report-body' });
  root.append(h('div', { class: 'report-layout' }, list, body));
  const buttons = {};
  for (const g of ['Statistical', 'Detailed', 'Managerial']) {
    list.append(h('h3', {}, g));
    for (const r of REPORTS.filter((x) => x.g === g)) {
      buttons[r.id] = h('button', { onclick: () => open(r) }, r.t);
      list.append(buttons[r.id]);
    }
  }
  open(REPORTS[0]);

  function open(rep) {
    Object.entries(buttons).forEach(([id, b]) => b.setAttribute('aria-current', String(id === rep.id)));
    const now = new Date();
    const f = [];
    if (rep.p.includes('bank')) f.push({ name: 'bank', label: 'Blood bank', type: 'select', lookup: 'banks', emptyLabel: 'All banks' });
    if (rep.p.includes('month')) f.push({ name: 'month', label: 'Month (1-12)', type: 'number', min: 1, max: 12, default: now.getMonth() + 1 });
    if (rep.p.includes('year')) f.push({ name: 'year', label: 'Year', type: 'number', default: now.getFullYear() });
    if (rep.p.includes('days')) f.push({ name: 'days', label: 'Within the next (days)', type: 'number', min: 1, default: 30 });
    if (rep.p.includes('threshold')) f.push({ name: 'threshold', label: 'Quantity below', type: 'number', min: 1, default: 1000 });
    const form = buildForm(f);
    const result = h('div', { class: 'panel' });
    let rows = [];
    const run = async () => {
      result.replaceChildren(h('p', { class: 'muted pad' }, 'Loading...'));
      try { rows = await api.get(`/api/reports/${rep.id}` + toQuery(form.values())); result.replaceChildren(autoTable(rows)); }
      catch (e) { result.replaceChildren(h('p', { class: 'error pad' }, e.message)); }
    };
    body.replaceChildren(h('h2', {}, rep.t), h('p', { class: 'report-desc' }, rep.d),
      h('div', { class: 'filters' }, f.length ? form.el : null,
        h('button', { class: 'btn primary', onclick: run }, 'Run report'),
        h('button', { class: 'btn', onclick: () => downloadCsv(rows, rep.id + '.csv') }, 'Export CSV'),
        h('button', { class: 'btn', onclick: () => window.print() }, 'Print')), result);
    if (f.length) form.el.style.cssText = 'display:flex;gap:12px;flex-wrap:wrap';
    run();
  }
}


async function bookPage(root) {
  root.append(pageHead('Book a donation', 'Donors must be 18-65 years old and weigh at least 50 kg. You can have one scheduled appointment at a time.'));
  const holder = h('div', { class: 'panel pad' });
  root.append(holder);
  let p = {};
  try { p = (await api.get('/api/donor/profile')).profile || {}; } catch {  }
  const v = lowerKeys(p);
  const form = buildForm([
    { name: 'f_name', label: 'First name', required: true }, { name: 'm_name', label: 'Middle name', required: true },
    { name: 'l_name', label: 'Last name', required: true }, { name: 'gender', label: 'Gender', type: 'select', options: opts(['Male', 'Female']), required: true },
    { name: 'date_of_birth', label: 'Date of birth', type: 'date', required: true, max: today() },
    { name: 'weight', label: 'Weight (kg)', type: 'number', min: 20, max: 300, step: '0.1', required: true },
    { name: 'email', label: 'Email', type: 'email', required: true }, { ...phonesField },
    { name: 'blood_type', label: 'Blood type', type: 'select', options: opts(BLOOD_TYPES), required: true },
    { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true },
    { name: 'appointment_date', label: 'Date', type: 'date', required: true, min: today(), max: addDays(90) }, timeField()], v);
  const error = h('p', { class: 'form-error', role: 'alert' });
  const submit = h('button', { class: 'btn primary', onclick: async (e) => {
    error.textContent = ''; e.target.disabled = true;
    try { await api.post('/api/donor/appointments', form.values()); toast('Appointment booked. Thank you!'); location.hash = '#/my-appointments'; }
    catch (ex) { error.textContent = ex.message; e.target.disabled = false; }
  } }, 'Book appointment');
  holder.append(form.el, error, h('div', { class: 'modal-actions' }, submit));
}
function myAppointmentsPage(root) {
  const scheduled = (r) => r.status === 'Scheduled';
  return crud({
    title: 'My appointments', noun: 'appointment', url: '/api/donor/appointments', empty: 'You have no appointments yet. Book your first donation.',
    headerButtons: () => [h('a', { class: 'btn primary', href: '#/book' }, 'Book a donation')],
    columns: [{ key: 'appointment_id', label: 'No.' }, { key: 'appointment_date', label: 'Date' }, { key: 'appointment_time', label: 'Time' },
      bankCol, { key: 'blood_type', label: 'Type', fmt: 'type' }, { key: 'status', label: 'Status', fmt: 'chip' }],
    actions: [
      { label: 'Move', show: scheduled, run: (r, reload) => formModal({
        title: 'Move appointment', fields: [{ name: 'appointment_date', label: 'Date', type: 'date', required: true, min: today(), max: addDays(90), default: r.appointment_date }, timeField()],
        onSubmit: (v) => api.put(`/api/donor/appointments/${r.appointment_id}/reschedule`, v)
      }).then((ok) => { if (ok) { toast('Appointment moved.'); reload(); } }) },
      { label: 'Cancel', cls: 'danger', show: scheduled, run: (r, reload) => confirmBox('Cancel this appointment?', 'Cancel it')
          .then(async (ok) => { if (ok) { await api.put(`/api/donor/appointments/${r.appointment_id}/cancel`); toast('Appointment cancelled.'); reload(); } }) }]
  }, root);
}
function historyPage(root) {
  return crud({
    title: 'My donations', noun: 'donation', url: '/api/donor/history', empty: 'No donations recorded yet.',
    subtitle: 'Every blood bag collected from you and where it stands.',
    columns: [{ key: 'bag_id', label: 'Bag' }, { key: 'receive_date', label: 'Donated on' }, bankCol, { key: 'blood_type', label: 'Type', fmt: 'type' },
      { key: 'volume', label: 'Volume (ml)', fmt: 'num' }, { key: 'testing', label: 'Lab test', fmt: 'chip' }, { key: 'availability', label: 'Status', fmt: 'chip' }]
  }, root);
}
function openCampaignsPage(root) {
  return crud({
    title: 'Campaigns you can join', noun: 'campaign', url: '/api/campaigns/open', empty: 'No campaigns are open right now.',
    columns: [{ key: 'campaign_name', label: 'Campaign' }, { key: 'target_location', label: 'Where' }, { key: 'start_date', label: 'Starts' },
      { key: 'end_date', label: 'Ends' }, { key: 'state', label: 'State', fmt: 'chip' }, { key: 'bank_email', label: 'Organised by' }]
  }, root);
}

function hospitalRequestsPage(root) {
  return crud({
    title: 'My blood requests', noun: 'request', url: '/api/hospital/requests', empty: 'You have no open requests.',
    subtitle: 'A request disappears once the blood bank fulfils it. Check the stock page to choose a bank that has your blood type.',
    columns: [{ key: 'request_id', label: 'Request' }, bankCol, { key: 'blood_type', label: 'Type', fmt: 'type' }, { key: 'volume', label: 'Volume (ml)', fmt: 'num' },
      { key: 'available_volume_ml', label: 'Bank stock now (ml)', fmt: 'num' }],
    fields: [{ name: 'blood_type', label: 'Blood type', type: 'select', options: opts(BLOOD_TYPES), required: true },
      { name: 'volume', label: 'Volume (ml)', type: 'number', min: 50, max: 20000, required: true },
      { name: 'bank_id', label: 'Blood bank', type: 'select', lookup: 'banks', required: true, full: true }],
    create: '/api/hospital/requests', createLabel: 'New request', edit: (r) => '/api/hospital/requests/' + r.request_id,
    del: (r) => '/api/hospital/requests/' + r.request_id, deleteMessage: () => 'Cancel this request?'
  }, root);
}
function stockPage(root) {
  return crud({
    title: 'Blood available now', noun: 'stock', url: '/api/stock/by-bank', empty: 'No usable stock of that type.',
    subtitle: 'Tested, available and unexpired blood at each blood bank.',
    filters: [{ name: 'type', label: 'Blood type', options: opts(BLOOD_TYPES) }],
    columns: [{ key: 'blood_type', label: 'Type', fmt: 'type' }, bankCol, { key: 'bank_email', label: 'Contact' },
      { key: 'bags', label: 'Bags', fmt: 'num' }, { key: 'volume_ml', label: 'Volume (ml)', fmt: 'num' }]
  }, root);
}
async function hospitalProfilePage(root) {
  root.append(pageHead('Hospital profile'));
  const p = lowerKeys(await api.get('/api/hospital/profile'));
  const form = buildForm([{ name: 'hospital_name', label: 'Hospital name', required: true, full: true },
    { name: 'email', label: 'Email', type: 'email', required: true }, phonesField, ...addressFields], p);
  const error = h('p', { class: 'form-error', role: 'alert' });
  root.append(h('div', { class: 'panel pad' }, form.el, error, h('div', { class: 'modal-actions' }, h('button', { class: 'btn primary', onclick: async () => {
    error.textContent = '';
    try { await api.put('/api/hospital/profile', form.values()); toast('Profile saved.'); } catch (e) { error.textContent = e.message; }
  } }, 'Save profile'))));
}

function myAccountPage(root) {
  root.append(pageHead('My account', `Signed in as ${state.me.username} (${state.me.role}).`));
  const form = buildForm([{ name: 'current_password', label: 'Current password', type: 'password', required: true, full: true },
    { name: 'new_password', label: 'New password', type: 'password', required: true, help: 'At least 8 characters with a letter and a digit.' },
    { name: 'confirm', label: 'Repeat new password', type: 'password', required: true }]);
  const error = h('p', { class: 'form-error', role: 'alert' });
  root.append(h('div', { class: 'panel pad', style: 'max-width:620px' }, h('h2', {}, 'Change password'), h('div', { style: 'height:12px' }), form.el, error,
    h('div', { class: 'modal-actions' }, h('button', { class: 'btn primary', onclick: async () => {
      error.textContent = '';
      const v = form.values();
      if (v.new_password !== v.confirm) { error.textContent = 'The two new passwords are not the same.'; return; }
      try { await api.post('/api/auth/change-password', { current_password: v.current_password, new_password: v.new_password }); toast('Password changed.'); location.reload(); }
      catch (e) { error.textContent = e.message; }
    } }, 'Change password'))));
}

const PAGES = [
  { id: 'dashboard', title: 'Overview', group: 'Today', roles: ['Admin', 'Employee', 'Doctor'], render: dashboardPage },
  { id: 'tests', title: 'Lab tests to do', group: 'Blood', roles: ['Doctor', 'Admin'], render: testsPage },
  { id: 'bags', title: 'Blood bags', group: 'Blood', roles: ['Admin', 'Employee', 'Doctor'], render: bagsPage },
  { id: 'appointments', title: 'Donor appointments', group: 'Blood', roles: ['Admin', 'Employee', 'Doctor'], render: appointmentsPage },
  { id: 'requests', title: 'Hospital requests', group: 'Blood', roles: ['Admin', 'Employee'], render: requestsPage },
  { id: 'patients', title: 'Patients', group: 'People', roles: ['Admin', 'Employee', 'Doctor'], render: patientsPage },
  { id: 'employees', title: 'Employees', group: 'People', roles: ['Admin'], render: (r) => staffPage(r, 'employees', 'employee', true, 'manager_id') },
  { id: 'doctors', title: 'Doctors', group: 'People', roles: ['Admin'], render: (r) => staffPage(r, 'doctors', 'doctor', false, 'manager_id') },
  { id: 'managers', title: 'Managers', group: 'People', roles: ['Admin'], render: (r) => staffPage(r, 'managers', 'manager', true, 'bank_id') },
  { id: 'hospitals', title: 'Hospitals', group: 'People', roles: ['Admin', 'Employee'], render: hospitalsPage },
  { id: 'banks', title: 'Blood banks', group: 'Network', roles: ['Admin'], render: banksPage },
  { id: 'branches', title: 'Branches', group: 'Network', roles: ['Admin'], render: branchesPage },
  { id: 'campaigns', title: 'Campaigns', group: 'Network', roles: ['Admin', 'Employee', 'Doctor'], render: campaignsPage },
  { id: 'supplies', title: 'Medical supplies', group: 'Network', roles: ['Admin', 'Employee'], render: suppliesPage },
  { id: 'suppliers', title: 'Suppliers', group: 'Network', roles: ['Admin', 'Employee'], render: suppliersPage },
  { id: 'machines', title: 'Machines', group: 'Network', roles: ['Admin', 'Employee'], render: machinesPage },
  { id: 'reports', title: 'Reports', group: 'Insight', roles: ['Admin'], render: reportsPage },
  { id: 'financials', title: 'Monthly financials', group: 'Insight', roles: ['Admin'], render: financialsPage },
  { id: 'accounts', title: 'Accounts', group: 'System', roles: ['Admin'], render: accountsPage },
  { id: 'book', title: 'Book a donation', group: 'Donating', roles: ['Donor'], render: bookPage },
  { id: 'my-appointments', title: 'My appointments', group: 'Donating', roles: ['Donor'], render: myAppointmentsPage },
  { id: 'history', title: 'My donations', group: 'Donating', roles: ['Donor'], render: historyPage },
  { id: 'open-campaigns', title: 'Campaigns', group: 'Donating', roles: ['Donor'], render: openCampaignsPage },
  { id: 'hospital-requests', title: 'My requests', group: 'Requests', roles: ['Hospital'], render: hospitalRequestsPage },
  { id: 'stock', title: 'Blood available now', group: 'Requests', roles: ['Hospital'], render: stockPage },
  { id: 'hospital-profile', title: 'Hospital profile', group: 'Requests', roles: ['Hospital'], render: hospitalProfilePage },
  { id: 'account', title: 'My account', group: 'Account', roles: ['Admin', 'Employee', 'Doctor', 'Donor', 'Hospital'], render: myAccountPage }
];
const HOME = { Admin: 'dashboard', Employee: 'dashboard', Doctor: 'dashboard', Donor: 'my-appointments', Hospital: 'hospital-requests' };
