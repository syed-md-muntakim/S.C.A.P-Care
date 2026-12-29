// Sprint 4 #15: prescription form - add/remove rows, medicine suggestions, live interaction check.
(function () {
    const cfg = window.rxConfig;
    const box = document.getElementById('rxItems');
    const tpl = document.getElementById('rxTemplate');
    const result = document.getElementById('checkResult');
    const overrideBox = document.getElementById('overrideBox');
    const token = document.querySelector('#rxForm input[name="__RequestVerificationToken"]');
    let timer = null, suggestTimer = null;

    const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

    function reindex() {
        box.querySelectorAll('[data-row]').forEach((row, i) => {
            row.querySelectorAll('[name]').forEach(el => { el.name = el.name.replace(/Items\[\d+\]/, 'Items[' + i + ']'); });
        });
    }

    function collect() {
        return Array.from(box.querySelectorAll('[data-row]')).map(row => {
            const o = {};
            row.querySelectorAll('[data-f]').forEach(el => { o[el.dataset.f] = el.value; });
            return {
                MedicineId: o.MedicineId ? parseInt(o.MedicineId, 10) : null,
                DrugName: o.DrugName || '', GenericName: o.GenericName || null, Strength: o.Strength || null, DosageForm: o.DosageForm || null,
                Dose: o.Dose || '', Frequency: o.Frequency || '', DurationDays: parseInt(o.DurationDays || '1', 10) || 1, Instructions: o.Instructions || null
            };
        }).filter(i => i.DrugName.trim() !== '');
    }

    function render(r) {
        const html = [];
        (r.allergies || []).forEach(a => html.push('<div class="warn-box allergy"><i class="bi bi-exclamation-octagon"></i> <strong>Allergy.</strong> ' + esc(a) + '</div>'));
        (r.duplicates || []).forEach(d => html.push('<div class="warn-box sev-1"><i class="bi bi-files"></i> <strong>Duplicate.</strong> ' + esc(d) + '</div>'));
        (r.interactions || []).forEach(w => {
            const sev = ['Minor', 'Moderate', 'Major', 'Contraindicated'].indexOf(w.severityText);
            html.push('<div class="warn-box sev-' + sev + '"><strong>' + esc(w.severityText) + ':</strong> ' + esc(w.drugA) + ' + ' + esc(w.drugB)
                + (w.withCurrentMedicine ? ' <em>(current medicine of the patient)</em>' : '') + '<br>' + esc(w.effect)
                + (w.management ? '<br><span class="opacity-75">What to do: ' + esc(w.management) + '</span>' : '') + '</div>');
        });
        if (!html.length) html.push('<div class="text-success"><i class="bi bi-check-circle"></i> No interaction, duplicate or allergy warning found.</div>');
        result.innerHTML = html.join('');
        overrideBox.classList.toggle('d-none', !r.requiresOverride);
    }

    async function check() {
        const items = collect();
        if (!items.length) { result.textContent = 'Add a medicine to run the check.'; overrideBox.classList.add('d-none'); return; }
        result.innerHTML = '<span class="text-muted">Checking...</span>';
        try {
            const res = await fetch(cfg.checkUrl, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token ? token.value : '' },
                body: JSON.stringify({ VisitId: cfg.visitId, PrescriptionId: cfg.prescriptionId, Items: items })
            });
            if (!res.ok) throw new Error();
            render(await res.json());
        } catch { result.innerHTML = '<span class="text-danger">The check could not run. It will still run when you issue the prescription.</span>'; }
    }
    const checkSoon = () => { clearTimeout(timer); timer = setTimeout(check, 700); };

    function addRow() {
        const html = tpl.innerHTML.replace(/__i__/g, box.querySelectorAll('[data-row]').length);
        box.insertAdjacentHTML('beforeend', html);
    }

    document.getElementById('addRow').addEventListener('click', addRow);
    document.getElementById('checkBtn').addEventListener('click', check);

    box.addEventListener('click', e => {
        const rm = e.target.closest('[data-remove]');
        if (rm) {
            if (box.querySelectorAll('[data-row]').length > 1) { rm.closest('[data-row]').remove(); reindex(); checkSoon(); }
            return;
        }
        const pick = e.target.closest('[data-pick]');
        if (pick) {
            const row = pick.closest('[data-row]');
            const m = JSON.parse(pick.dataset.pick);
            const set = (f, v) => { const el = row.querySelector('[data-f="' + f + '"]'); if (el) el.value = v ?? ''; };
            set('DrugName', m.name); set('GenericName', m.genericName); set('Strength', m.strength); set('DosageForm', m.dosageForm); set('MedicineId', m.id);
            row.querySelector('[data-suggest]').classList.add('d-none');
            check();
        }
    });

    box.addEventListener('input', e => {
        const el = e.target;
        if (el.dataset.f === 'DrugName') {
            const row = el.closest('[data-row]');
            row.querySelector('[data-f="MedicineId"]').value = '';   // typed by hand: no longer linked to an inventory item
            row.querySelector('[data-f="GenericName"]').value = '';
            clearTimeout(suggestTimer);
            const list = row.querySelector('[data-suggest]');
            suggestTimer = setTimeout(async () => {
                const q = el.value.trim();
                if (q.length < 2) { list.classList.add('d-none'); return; }
                try {
                    const res = await fetch(cfg.medicinesUrl + '?q=' + encodeURIComponent(q));
                    const items = await res.json();
                    list.innerHTML = items.map(m => '<button type="button" class="list-group-item list-group-item-action small" data-pick=\'' + esc(JSON.stringify(m)).replace(/'/g, '&#39;') + '\'>'
                        + esc(m.name) + (m.strength ? ' ' + esc(m.strength) : '') + (m.genericName ? ' <span class="text-muted">(' + esc(m.genericName) + ')</span>' : '')
                        + (m.inStock ? '' : ' <span class="badge bg-secondary">out of stock</span>') + '</button>').join('');
                    list.classList.toggle('d-none', items.length === 0);
                } catch { list.classList.add('d-none'); }
            }, 250);
        }
    });
    box.addEventListener('change', e => { if (e.target.dataset.f === 'DrugName' || e.target.dataset.f === 'GenericName') checkSoon(); });
    box.addEventListener('focusout', e => { if (e.target.dataset && e.target.dataset.f === 'DrugName') checkSoon(); });

    document.addEventListener('click', e => { if (!e.target.closest('[data-suggest]') && !e.target.closest('[data-f="DrugName"]')) document.querySelectorAll('[data-suggest]').forEach(l => l.classList.add('d-none')); });

    if (collect().length) check();
})();
