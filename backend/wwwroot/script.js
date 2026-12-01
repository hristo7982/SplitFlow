const byId = id => document.getElementById(id);
const form = byId('expense');
const fields = form.elements;
const groups = byId('groups');
// When frontend is served separately on port 5500, send requests to the local API.
// For deployment, set window.SPLITFLOW_API_BASE to the HTTPS API origin before this script loads.
const apiBase = window.SPLITFLOW_API_BASE ?? (location.port === '5500' ? 'http://127.0.0.1:5168' : '');
const money = cents => (cents / 100).toLocaleString('bg-BG', {style:'currency', currency:'EUR'});
function row(container,left,right) {
  const line = document.createElement('div');
  line.className = 'row';
  for (const value of [left,right]) {
    const cell = document.createElement('span');
    cell.textContent = value;
    line.append(cell);
  }
  container.append(line);
  return line;
}
function renderTimeline(entries) {
  const history = byId('history');
  history.replaceChildren();
  if (!entries.length) {
    history.textContent = 'Тук ще се показват разходите и плащанията на групата.';
    return;
  }

  const days = new Map();
  for (const entry of entries) {
    if (!days.has(entry.date)) days.set(entry.date, []);
    days.get(entry.date).push(entry);
  }

  const formatter = new Intl.DateTimeFormat('bg-BG', {
    weekday: 'long', day: 'numeric', month: 'long', year: 'numeric'
  });
  for (const day of [...days.keys()].sort().reverse()) {
    const items = days.get(day);
    const block = document.createElement('div');
    block.className = 'timeline-day';
    const heading = document.createElement('h3');
    heading.textContent = formatter.format(new Date(day + 'T12:00:00'));
    block.append(heading);

    let total = 0;
    for (const entry of items.reverse()) {
      const title = entry.payment ? 'Уредена сметка' : entry.title;
      const line = row(block, title, money(entry.amount));
      const detail = document.createElement('small');
      if (entry.payment) {
        detail.textContent = entry.from + ' → ' + entry.to;
        line.classList.add('settled-entry');
      } else {
        detail.textContent = entry.category + ' · Платено от ' + entry.payer;
        total += entry.amount;
      }
      line.firstElementChild.append(detail);
    }
    row(block, 'Разходи за деня', money(total)).classList.add('day-total');
    history.append(block);
  }
}

function renderStats(expenses) {
  const month = byId('month');
  const previous = month.value;
  const months = [...new Set(expenses.map(e=>e.date.slice(0,7)))].sort().reverse();
  month.replaceChildren(new Option('Всички месеци',''),...months.map(m=>new Option(m,m)));
  if (months.includes(previous)) month.value = previous;
  const totals = {};
  for (const e of expenses.filter(e=>e.date.startsWith(month.value))) totals[e.category]=(totals[e.category]||0)+e.amount;
  const stats = byId('stats');
  stats.replaceChildren();
  for (const [category,amount] of Object.entries(totals)) {
    row(stats,category,money(amount));
    const bar = document.createElement('progress');
    bar.setAttribute('aria-label',category);
    bar.max = Object.values(totals).reduce((a,b)=>a+b,0);
    bar.value = amount;
    stats.append(bar);
  }
  if (!expenses.length) stats.textContent = 'Добави първия разход за групата.';
}
const views = document.querySelectorAll('[data-panel]');
views.forEach(button => {
  button.onclick = () => {
    views.forEach(view => {
      const active = view === button;
      byId(view.dataset.panel).hidden = !active;
      view.setAttribute('aria-pressed', String(active));
    });
  };
});

let token = sessionStorage.getItem('splitflow-token');
let user;
let members = [];
let expenses = [];
let groupId = '';
let register = false;

async function api(path, method = 'GET', body) {
  const headers = { 'Content-Type': 'application/json' };
  if (token) headers.Authorization = 'Bearer ' + token;
  const response = await fetch(apiBase + '/api/' + path, {
    method, headers, body: body === undefined ? undefined : JSON.stringify(body)
  });
  if (response.status === 204) return;
  const result = await response.json().catch(() => ({}));
  if (!response.ok) {
    if (response.status === 401 && token) logout();
    throw new Error(result.message || result.title || 'Грешка при заявката (' + response.status + ').');
  }
  return result;
}
function logout() {
  sessionStorage.removeItem('splitflow-token');
  location.reload();
}
// Keep the selected group stable while a request is in progress.
async function run(action) {
  document.body.inert = true;
  byId('message').textContent = '';
  try { await action(); }
  catch (error) { alert(error.message); }
  finally { document.body.inert = false; }
}
function submit(id, action) {
  byId(id).onsubmit = event => {
    event.preventDefault();
    run(action);
  };
}
function groupApi(endpoint = '', method, body) {
  return api('groups/' + groupId + endpoint, method, body);
}
async function loadGroups(preferred) {
  const list = await api('groups');
  groups.replaceChildren(...list.map(g => new Option(g.name, g.id)));
  byId('workspace').hidden = true;
  byId('empty').hidden = Boolean(list.length);
  if (!list.length) return;
  if (list.some(g => g.id === preferred)) groups.value = preferred;
  await loadGroup();
}
const cents = value => Math.round(value * 100);
async function loadGroup() {
  groupId = groups.value;
  byId('workspace').hidden = true;
  const [group, people, items, payments, summary] = await Promise.all([
    groupApi(), groupApi('/members'), groupApi('/expenses'), groupApi('/settlements'), groupApi('/balances')
  ]);
  members = people;
  const owner = group.createdById === user.id;
  byId('deleteGroup').hidden = !owner;
  byId('memberForm').hidden = !owner;
  byId('title').textContent = group.name;
  byId('members').textContent = people.map(p => p.displayName).join(' · ');
  fields.payer.replaceChildren(...people.map(p => new Option(p.displayName,p.userId)));
  fields.payer.value = user.id;
  expenses = items.map(e => ({
    title:e.description, category:e.category, amount:cents(e.amount),
    date:e.createdAtUtc.slice(0,10), payer:e.paidBy, timestamp:e.createdAtUtc
  }));
  const entries = expenses.concat(payments.map(p => ({
    payment:true, from:p.fromName, to:p.toName, amount:cents(p.amount),
    date:p.paidAtUtc.slice(0,10), timestamp:p.paidAtUtc
  }))).sort((a,b) => a.timestamp.localeCompare(b.timestamp));
  renderTimeline(entries);
  byId('expenseCount').textContent = 'Брой разходи: ' + items.length;
  byId('total').textContent = money(expenses.reduce((sum,e) => sum + e.amount,0));
  renderStats(expenses);
  const balances = byId('balances');
  balances.replaceChildren();
  summary.balances.forEach((p,i) => {
    const line = row(balances,p.displayName,money(Math.abs(cents(p.netBalance))));
    const amount = line.lastElementChild;
    const status = document.createElement('small');
    status.textContent = p.netBalance < 0 ? 'Дължи' : p.netBalance > 0 ? 'Получава' : 'Изравнен баланс';
    amount.prepend(status);
    amount.className = p.netBalance < 0 ? 'negative' : 'positive';
    const avatar = document.createElement('i');
    avatar.className = 'avatar tone-' + i % 4;
    avatar.textContent = p.displayName.trim().slice(0,1).toUpperCase();
    line.prepend(avatar);
    if (owner && p.userId !== group.createdById) {
      const remove = document.createElement('button');
      remove.textContent = 'Премахни';
      remove.className = 'danger';
      remove.onclick = () => run(async () => {
        if (!confirm('Премахване на ' + p.displayName + '?')) return;
        await groupApi('/members/' + p.userId,'DELETE');
        await loadGroup();
      });
      line.append(remove);
    }
  });
  const debts = byId('debts');
  debts.replaceChildren();
  for (const transfer of summary.suggestedTransfers) {
    const line = row(debts,transfer.fromName + ' → ' + transfer.toName,money(cents(transfer.amount)));
    if (transfer.fromUserId === user.id) {
      const button = document.createElement('button');
      button.textContent = 'Платих';
      button.onclick = () => run(async () => {
        await groupApi('/settlements','POST',transfer);
        await loadGroup();
      });
      line.append(button);
    } else {
      const note = document.createElement('small');
      note.textContent = 'Длъжникът отбелязва плащането';
      line.append(note);
    }
  }
  if (!debts.children.length) debts.textContent = 'Всички сметки са уредени.';
  byId('workspace').hidden = false;
}
function shareInputs() {
  const box = byId('shares');
  box.replaceChildren();
  if (fields.mode.value === 'equal') return;
  for (const person of members) {
    const label = document.createElement('label');
    label.textContent = person.displayName + (fields.mode.value === 'exact' ? ' (€)' : ' (%)');
    const input = document.createElement('input');
    Object.assign(input,{type:'number',min:'0',step:'0.01',required:true});
    label.append(input);
    box.append(label);
  }
}
byId('toggleAuth').onclick = () => {
  register = !register;
  byId('nameLabel').hidden = !register;
  byId('loginForm').elements.displayName.required = register;
  byId('submitAuth').textContent = register ? 'Регистрация' : 'Вход';
  byId('toggleAuth').textContent = register ? 'Имам профил' : 'Създай профил';
};
async function enter() {
  user = await api('auth/me');
  byId('auth').hidden = true;
  byId('actions').hidden = false;
  await loadGroups();
}
submit('loginForm',async () => {
  const body = Object.fromEntries(new FormData(byId('loginForm')));
  const result = await api(register ? 'auth/register' : 'auth/login','POST',body);
  token = result.token;
  sessionStorage.setItem('splitflow-token',token);
  byId('loginForm').reset();
  await enter();
});
byId('logout').onclick = logout;
groups.onchange = () => run(loadGroup);
byId('month').onchange = () => renderStats(expenses);
byId('newGroup').onclick = () => byId('dialog').showModal();
byId('cancel').onclick = () => byId('dialog').close();
submit('groupForm',async () => {
  const f = byId('groupForm');
  const newGroup = await api('groups','POST',{name:f.elements.name.value.trim()});
  f.reset();
  byId('dialog').close();
  await loadGroups(newGroup.id);
});
submit('memberForm',async () => {
  const f = byId('memberForm');
  await groupApi('/members','POST',{email:f.elements.member.value.trim()});
  f.reset();
  await loadGroup();
});
byId('deleteGroup').onclick = () => run(async () => {
  if (!confirm('Да изтрия ли групата заедно с всичките ѝ записи?')) return;
  await groupApi('','DELETE');
  await loadGroups();
});
byId('openExpense').onclick = () => {
  form.reset();
  fields.payer.value = user.id;
  fields.date.valueAsNumber = Date.now() - new Date().getTimezoneOffset()*60000;
  shareInputs();
  byId('expenseDialog').showModal();
};
fields.mode.onchange = shareInputs;
byId('closeExpense').onclick = () => byId('expenseDialog').close();
submit('expense',async () => {
  const inputs = [...byId('shares').querySelectorAll('input')];
  const type = fields.mode.value;
  const shares = members.map((p,i) => {
    const share = {userId:p.userId};
    if (type === 'exact') share.amount = inputs[i].valueAsNumber;
    if (type === 'percent') share.percent = inputs[i].valueAsNumber;
    return share;
  });
  await groupApi('/expenses','POST',{
    description:fields.title.value.trim(), category:fields.category.value,
    amount:fields.amount.valueAsNumber, paidById:fields.payer.value,
    date:fields.date.value, splitType:type === 'percent' ? 'percentage' : type, shares
  });
  byId('expenseDialog').close();
  await loadGroup();
});
if (token) run(enter);
