// Lab catalog: tick tests, see the running total, then continue to the order form.
(function () {
    var checks = document.querySelectorAll('.test-check');
    var bar = document.getElementById('orderBar');
    if (!checks.length || !bar) return;
    var count = document.getElementById('selCount');
    var total = document.getElementById('selTotal');
    var btn = document.getElementById('orderBtn');

    function update() {
        var n = 0, sum = 0;
        checks.forEach(function (c) {
            var row = c.closest('tr');
            if (c.checked) { n++; sum += parseFloat(c.getAttribute('data-price')) || 0; }
            if (row) row.classList.toggle('selected', c.checked);
        });
        count.textContent = n;
        total.textContent = sum.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
        btn.disabled = n === 0;
    }
    checks.forEach(function (c) { c.addEventListener('change', update); });
    update();
})();
