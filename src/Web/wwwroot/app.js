const $ = s => document.querySelector(s), form = $('#filters');
const get = async u => { const r = await fetch(u); if (!r.ok) throw new Error((await r.json().catch(() => ({}))).detail || `Request failed (${r.status})`); return r.json(); };
const el = (tag, text, cls) => { const e = document.createElement(tag); if (text != null) e.textContent = text; if (cls) e.className = cls; return e; };
let page = 1, latest = 0, open = null;

function chart(years) {
  const y = years.filter(d => d.year >= 2018), W = 1000, H = 230, bottom = 28, top = 18, w = W / y.length, max = Math.max(...y.map(d => d.slowTenthDays));
  const h = v => (H - bottom - top) * v / max;
  $('#chart').innerHTML = `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${y.map(d => `${d.year}: median ${d.medianDays} days`).join(', ')}">` + y.map((d, i) => {
    const x = i * w + w * .18, bw = w * .64, base = H - bottom;
    return `<rect class="slow" x="${x}" y="${base - h(d.slowTenthDays)}" width="${bw}" height="${h(d.slowTenthDays)}" rx="2"/><rect class="mid" x="${x}" y="${base - h(d.medianDays)}" width="${bw}" height="${h(d.medianDays)}" rx="2"/>
<text x="${x + bw / 2}" y="${base - h(d.slowTenthDays) - 5}" text-anchor="middle">${Math.round(d.slowTenthDays)}</text><text class="v" x="${x + bw / 2}" y="${H - 9}" text-anchor="middle">${d.year}: ${Math.round(d.medianDays)}</text>`;
  }).join('') + '</svg>';
}

async function list() {
  const mine = ++latest, q = new URLSearchParams([...new FormData(form)].filter(([, v]) => v !== ''));
  q.set('page', page);
  try {
    const r = await get('/api/permits?' + q);
    if (mine !== latest) return; // an older, slower answer must not replace a newer one
    $('#rows').replaceChildren(...r.items.map(p => {
      const tr = el('tr'), first = el('td'), b = el('button', p.number, 'open');
      b.onclick = () => show(p.id);
      first.append(b, p.notes ? ` · ${p.notes} note${p.notes > 1 ? 's' : ''}` : '');
      const kw = el('td', p.arrayKw ?? '–', 'n');
      if (p.sizeWarning) kw.prepend(el('span', 'check ', 'warn'));
      tr.append(first, el('td', p.issued), el('td', p.daysToIssue, 'n'), kw, el('td', p.batteryKwh ?? '–', 'n'), el('td', p.status ? p.status[0] + p.status.slice(1).toLowerCase() : '–'));
      return tr;
    }));
    const pages = Math.max(1, Math.ceil(r.total / r.size));
    $('#where').textContent = r.total ? `Page ${page} of ${pages}, ${r.total.toLocaleString()} permits` : 'No permits match these filters';
    $('#prev').disabled = page <= 1; $('#next').disabled = page >= pages;
  } catch (e) { if (mine === latest) $('#where').textContent = e.message; }
}

async function show(id) {
  const p = await get('/api/permits/' + encodeURIComponent(id));
  open = id;
  $('#d-title').textContent = 'Permit ' + p.number; $('#d-text').textContent = p.description;
  const facts = { Applied: p.applied, Issued: `${p.issued} (${p.daysToIssue} days)`, Panels: p.arrayKw && p.arrayKw + ' kW', Inverter: p.inverterKw && p.inverterKw + ' kW', Battery: p.batteryKwh && p.batteryKwh + ' kWh', Roof: p.roof, 'Size check': p.sizeWarning, 'Reported cost': p.reportedCost && '$' + p.reportedCost.toLocaleString() };
  $('#d-facts').replaceChildren(...Object.entries(facts).filter(([, v]) => v).flatMap(([k, v]) => [el('dt', k), el('dd', v)]));
  $('#d-notes').replaceChildren(...p.notes.map(n => el('li', n.text)));
  $('#note-error').textContent = '';
  if (!$('#detail').open) $('#detail').showModal();
}
$('.close').onclick = () => $('#detail').close();
$('#note').onsubmit = async e => {
  e.preventDefault();
  const r = await fetch(`/api/permits/${encodeURIComponent(open)}/notes`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ text: e.target.text.value }) });
  if (!r.ok) { $('#note-error').textContent = 'The note was not saved. It needs 1 to 500 characters.'; return; }
  e.target.reset(); await show(open); list();
};
let wait; form.oninput = () => { clearTimeout(wait); wait = setTimeout(() => { page = 1; list(); }, 200); };
form.onsubmit = e => e.preventDefault();
$('#prev').onclick = () => { page--; list(); }; $('#next').onclick = () => { page++; list(); };
get('/api/stats').then(s => {
  $('#summary').textContent = `${s.permits.toLocaleString()} permits for solar panels since ${s.years[0].year}. The system size could be read from ${Math.round(100 * s.withSize / s.permits)}% of them, and ${s.wrongUnit} of those sizes were probably typed in megawatts instead of kilowatts.`;
  chart(s.years); form.year.append(...s.years.map(y => new Option(y.year, y.year)).reverse());
}).catch(e => $('#summary').textContent = e.message);
list();
