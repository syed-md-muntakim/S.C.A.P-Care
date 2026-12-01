// Invoice form: dynamic line items, re-indexed for model binding, and a live total preview.
// The calculation mirrors InvoiceCalculator in BillingService.cs (the server recalculates and is authoritative).
(function () {
    var rows = document.getElementById('itemRows');
    if (!rows) return;

    var form = document.getElementById('invoiceForm');
    var categories = [['Consultation', 'Consultation'], ['LabTest', 'Lab test'], ['Medicine', 'Medicine'], ['Procedure', 'Procedure'], ['BedCharge', 'Bed / cabin'], ['Other', 'Other']];

    function round(n) { return Math.round((n + Number.EPSILON) * 100) / 100; }
    function money(n) { return 'BDT ' + n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
    function num(el) { var v = parseFloat(el && el.value); return isNaN(v) ? 0 : v; }
    function byName(name) { return form.querySelector('[name="' + name + '"]'); }

    function cell(tr, child) { var td = document.createElement('td'); td.appendChild(child); tr.appendChild(td); return td; }
    function input(field, type, value, attrs) {
        var el = document.createElement('input');
        el.type = type; el.className = 'form-control form-control-sm'; el.setAttribute('data-field', field); el.value = value;
        Object.keys(attrs || {}).forEach(function (k) { el.setAttribute(k, attrs[k]); });
        el.addEventListener('input', calc);
        return el;
    }

    function addRow(item) {
        item = item || { category: 'Other', description: '', quantity: 1, unitPrice: 0 };
        var tr = document.createElement('tr');

        var sel = document.createElement('select');
        sel.className = 'form-select form-select-sm'; sel.setAttribute('data-field', 'Category');
        categories.forEach(function (c) {
            var o = document.createElement('option'); o.value = c[0]; o.textContent = c[1];
            if (c[0] === item.category) o.selected = true;
            sel.appendChild(o);
        });
        cell(tr, sel);
        cell(tr, input('Description', 'text', item.description || '', { maxlength: '200', placeholder: 'Service or item' }));
        cell(tr, input('Quantity', 'number', item.quantity || 1, { required: 'required', min: '1', max: '1000', step: '1' })).style.width = '90px';
        cell(tr, input('UnitPrice', 'number', item.unitPrice || 0, { required: 'required', min: '0', step: '0.01' })).style.width = '130px';

        var total = document.createElement('span'); total.className = 'line-total fw-semibold'; total.textContent = money(0);
        var td = cell(tr, total); td.className = 'text-end text-nowrap';

        var del = document.createElement('button');
        del.type = 'button'; del.className = 'btn btn-sm btn-outline-danger'; del.title = 'Remove line'; del.innerHTML = '<i class="bi bi-x-lg"></i>';
        del.addEventListener('click', function () {
            if (rows.children.length > 1) { tr.remove(); reindex(); calc(); }
        });
        cell(tr, del);

        rows.appendChild(tr);
        reindex(); calc();
    }

    // Model binding needs Items[0], Items[1], ... without gaps.
    function reindex() {
        Array.prototype.forEach.call(rows.children, function (tr, i) {
            tr.querySelectorAll('[data-field]').forEach(function (el) { el.name = 'Items[' + i + '].' + el.getAttribute('data-field'); });
        });
    }

    function calc() {
        var subtotal = 0;
        Array.prototype.forEach.call(rows.children, function (tr) {
            var qty = num(tr.querySelector('[data-field="Quantity"]'));
            var price = num(tr.querySelector('[data-field="UnitPrice"]'));
            var line = round(qty * price);
            subtotal += line;
            tr.querySelector('.line-total').textContent = money(line);
        });
        subtotal = round(subtotal);

        var dType = byName('DiscountType').value, dVal = num(byName('DiscountValue'));
        var discount = 0;
        if (dType === 'Percent') discount = round(subtotal * Math.min(Math.max(dVal, 0), 100) / 100);
        else if (dType === 'Fixed') discount = Math.min(round(Math.max(dVal, 0)), subtotal);
        var after = round(subtotal - discount);

        var cov = Math.min(Math.max(num(byName('InsuranceCoveragePercent')), 0), 100);
        var limit = num(byName('InsuranceCoverageLimit'));
        var insurance = round(after * cov / 100);
        if (limit > 0) insurance = Math.min(insurance, limit);
        insurance = Math.min(insurance, after);
        var payable = round(after - insurance);

        set('tSubtotal', money(subtotal)); set('tDiscount', '- ' + money(discount));
        set('tAfter', money(after)); set('tInsurance', '- ' + money(insurance)); set('tPayable', money(payable));
        var dv = byName('DiscountValue'); if (dv) dv.disabled = dType === 'None';
        var dr = byName('DiscountReason'); if (dr) dr.disabled = dType === 'None';
    }
    function set(id, text) { var el = document.getElementById(id); if (el) el.textContent = text; }

    // initial rows come from the server as JSON (so they survive a validation error round-trip)
    var initial = [];
    try { initial = JSON.parse(document.getElementById('initialItems').textContent); } catch (e) { initial = []; }
    (initial.length ? initial : [null]).forEach(addRow);

    document.getElementById('addItem').addEventListener('click', function () { addRow(null); });
    ['DiscountType', 'DiscountValue', 'InsuranceCoveragePercent', 'InsuranceCoverageLimit'].forEach(function (n) {
        var el = byName(n); if (el) { el.addEventListener('input', calc); el.addEventListener('change', calc); }
    });

    form.addEventListener('submit', function () {
        // drop completely empty lines, then make the indexes contiguous
        Array.prototype.slice.call(rows.children).forEach(function (tr) {
            var d = tr.querySelector('[data-field="Description"]').value.trim();
            var p = num(tr.querySelector('[data-field="UnitPrice"]'));
            if (!d && p === 0 && rows.children.length > 1) tr.remove();
        });
        reindex();
    });
    calc();
})();
