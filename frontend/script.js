const byId = id => document.getElementById(id);
const form = byId('expense');
const fields = form.elements;
const groups = byId('groups');
const storageKey = 'splitflow-demo-v1';
const money = cents => (cents / 100).toLocaleString('bg-BG', {style:'currency', currency:'EUR'});
const today = new Date();
const date = [today.getFullYear(), String(today.getMonth()+1).padStart(2,'0'), String(today.getDate()).padStart(2,'0')].join('-');
fields.date.value = date;

const demo = {
  name:'Море 2026', people:['Мария','Иван','Елена'],
  entries:[{title:'Вечеря на плажа',category:'Храна',date,payer:0,amount:6000,shares:[2000,2000,2000]}]
};
let data = [demo];
try {
  const saved = JSON.parse(localStorage.getItem(storageKey));
  if (Array.isArray(saved)) data = saved;
} catch { /* Start with the example if storage is unavailable. */ }
let selected = 0;
const group = () => data[selected];

function activeMembers() {
  const removed = group().removed || [];
  return group().people.map((name,id) => ({name,id})).filter(person => !removed.includes(person.id));
}
const normalizeName = name => name.trim().toLocaleLowerCase('bg');

function save() {
  try { localStorage.setItem(storageKey,JSON.stringify(data)); }
  catch { alert('Промяната е видима, но браузърът не успя да я запази.'); }
}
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
function setGroup(index) {
  selected = index;
  byId('workspace').hidden = !data.length;
  byId('empty').hidden = Boolean(data.length);
  if (!data.length) return;
  byId('memberForm').reset();
  byId('openExpense').disabled = !activeMembers().length;
  groups.replaceChildren(...data.map((g,i) => new Option(g.name,i)));
  groups.value = index;
  fields.payer.replaceChildren(...activeMembers().map(person => new Option(person.name,person.id)));
  form.reset();
  fields.date.value = date;
  byId('month').replaceChildren();
  showShareInputs();
  render();
}
function showShareInputs() {
  const box = byId('shares');
  box.replaceChildren();
  if (fields.mode.value === 'equal') return;
  for (const {name} of activeMembers()) {
    const label = document.createElement('label');
    label.textContent = name + (fields.mode.value === 'percent' ? ' (%)' : ' (€)');
    const input = document.createElement('input');
    Object.assign(input,{type:'number',min:'0',step:'.01',required:true});
    label.append(input);
    box.append(label);
  }
}
// Allocate leftover cents to the largest fractional shares.
function split(amount) {
  const mode = fields.mode.value;
  const parts = [...byId('shares').querySelectorAll('input')].map(el => Math.round(el.valueAsNumber*100));
  if (mode === 'exact') return parts.reduce((a,b)=>a+b,0) === amount ? parts : null;
  const weights = mode === 'equal' ? activeMembers().map(()=>1) : parts;
  const sum = weights.reduce((a,b)=>a+b,0);
  if (mode === 'percent' && sum !== 10000) return null;
  const shares = weights.map(w=>Math.floor(amount*w/sum));
  const order = weights.map((w,i)=>({i,remainder:amount*w%sum})).sort((a,b)=>b.remainder-a.remainder);
  const remaining = amount - shares.reduce((a,b)=>a+b,0);
  for (let i=0;i<remaining;i++) shares[order[i].i]++;
  return shares;
}
form.onsubmit = event => {
  event.preventDefault();
  const title = fields.title.value.trim();
  if (!title) return alert('Въведи описание.');
  const amount = Math.round(fields.amount.valueAsNumber*100);
  const parts = split(amount);
  if (!parts) return alert(fields.mode.value === 'exact' ? 'Сборът трябва да съвпада със сумата.' : 'Процентите трябва да са общо 100.');
  const shares = group().people.map(() => 0);
  activeMembers().forEach((person,index) => { shares[person.id] = parts[index]; });
  group().entries.push({title,amount,shares,date:fields.date.value,payer:Number(fields.payer.value),category:fields.category.value});
  save();
  byId('expenseDialog').close();
  setGroup(selected);
};
function renderTimeline(entries, people) {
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
        detail.textContent = people[entry.from] + ' → ' + people[entry.to];
        line.classList.add('settled-entry');
      } else {
        detail.textContent = entry.category + ' · Платено от ' + people[entry.payer];
        total += entry.amount;
      }
      line.firstElementChild.append(detail);
    }
    row(block, 'Разходи за деня', money(total)).classList.add('day-total');
    history.append(block);
  }
}

function render() {
  const {name,people,entries} = group();
  const balances = people.map(()=>0);
  const expenses = entries.filter(e=>!e.payment);
  byId('title').textContent = name;
  byId('members').textContent = activeMembers().map(person => person.name).join(' · ') || 'Добави първия участник.';
  byId('total').textContent = money(expenses.reduce((s,e)=>s+e.amount,0));
  renderTimeline(entries, people);
  for (const e of entries) {
    if (e.payment) {
      balances[e.from] += e.amount;
      balances[e.to] -= e.amount;
    } else {
      balances[e.payer] += e.amount;
      e.shares.forEach((v,i)=>balances[i]-=v);
    }
  }
  byId('balances').replaceChildren();
  byId('expenseCount').textContent = expenses.length === 1 ? '1 записан разход' : expenses.length + ' записани разхода';
  balances.forEach((balance,index) => {
    const removed = group().removed?.includes(index);
    if (removed && !balance) return;
    const label = removed ? people[index] + ' (бивш участник)' : people[index];
    const line = row(byId('balances'), label, money(Math.abs(balance)));
    const avatar = document.createElement('i');
    avatar.className = 'avatar tone-' + (index % 4);
    avatar.textContent = people[index].trim().split(/\s+/).slice(0,2).map(word=>word[0]).join('').toUpperCase();
    avatar.setAttribute('aria-hidden','true');
    line.prepend(avatar);
    const amount = line.lastElementChild;
    amount.className = balance < 0 ? 'negative' : balance > 0 ? 'positive' : '';
    const status = document.createElement('small');
    status.textContent = balance < 0 ? 'Дължи' : balance > 0 ? 'Получава' : 'Изравнен баланс';
    amount.prepend(status);
    if (!removed) {
      const remove = document.createElement('button');
      remove.className = 'danger';
      remove.textContent = 'Премахни';
      remove.setAttribute('aria-label', 'Премахни ' + people[index]);
      remove.onclick = () => {
        if (!confirm('Премахване на ' + people[index] + ' от групата? Старите сметки се запазват.')) return;
        group().removed ??= [];
        group().removed.push(index);
        save();
        setGroup(selected);
      };
      line.append(remove);
    }
  });
  const debts = byId('debts');
  debts.replaceChildren();
  const remaining = [...balances];
  for (let from=0;from<people.length;from++) {
    for (let to=0;to<people.length && remaining[from]<0;to++) {
      if (remaining[to]<=0) continue;
      const amount = Math.min(-remaining[from],remaining[to]);
      remaining[from]+=amount;
      remaining[to]-=amount;
      const line = row(debts,people[from]+' → '+people[to],money(amount));
      const button = document.createElement('button');
      button.textContent = 'Платено';
      button.onclick = () => {
        group().entries.push({payment:true,from,to,amount,date});
        save();
        render();
      };
      line.append(button);
    }
  }
  if (!debts.children.length) debts.textContent = 'Всички сметки са уредени.';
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
fields.mode.onchange = showShareInputs;
groups.onchange = () => setGroup(Number(groups.value));
byId('month').onchange = render;
byId('newGroup').onclick = () => byId('dialog').showModal();
byId('cancel').onclick = () => byId('dialog').close();
byId('groupForm').onsubmit = event => {
  event.preventDefault();
  const f = event.currentTarget;
  const name = f.elements.name.value.trim();
  const people = f.elements.people.value.split('\n').map(s=>s.trim()).filter(Boolean);
  if (!name || new Set(people.map(normalizeName)).size!==people.length) return alert('Въведи име на групата и използвай различни имена за участниците.');
  data.push({name,people,entries:[]});
  save();
  setGroup(data.length-1);
  f.reset();
  byId('dialog').close();
};
byId('memberForm').onsubmit = event => {
  event.preventDefault();
  const name = event.currentTarget.elements.member.value.trim();
  if (!name) return alert('Въведи име.');
  const current = group();
  const id = current.people.findIndex(person => normalizeName(person) === normalizeName(name));
  if (id === -1) current.people.push(name);
  else if (current.removed?.includes(id)) current.removed = current.removed.filter(value => value !== id);
  else return alert('Този участник вече е в групата.');
  save();
  setGroup(selected);
};
byId('deleteGroup').onclick = () => {
  if (!confirm('Да се изтрие ли групата „' + group().name + '“ с всичките ѝ разходи и плащания?')) return;
  data.splice(selected,1);
  save();
  setGroup(Math.max(0,selected-1));
};
setGroup(0);

byId('openExpense').onclick = () => byId('expenseDialog').showModal();
byId('closeExpense').onclick = () => byId('expenseDialog').close();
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
