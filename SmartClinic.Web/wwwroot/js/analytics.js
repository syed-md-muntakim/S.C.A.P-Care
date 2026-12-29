// Sprint 4 #18: draws every <canvas data-an="{json}"> of the analytics page with Chart.js (bar, stacked bar, doughnut).
(function () {
    if (!window.Chart) return;
    var style = getComputedStyle(document.body);
    Chart.defaults.color = style.color;
    Chart.defaults.font.family = style.fontFamily;

    function money(v) { return 'Tk ' + Number(v).toLocaleString(undefined, { maximumFractionDigits: 0 }); }

    document.querySelectorAll('canvas[data-an]').forEach(function (canvas) {
        var c = JSON.parse(canvas.getAttribute('data-an'));
        var doughnut = c.type === 'doughnut';
        var datasets = c.series.map(function (s) {
            return doughnut
                ? { label: s.name, data: s.values, backgroundColor: c.colors || ['#5b21b6'], borderWidth: 0 }
                : { label: s.name, data: s.values, backgroundColor: s.color || '#5b21b6', borderWidth: 0, borderRadius: 3 };
        });

        new Chart(canvas, {
            type: c.type,
            data: { labels: c.labels, datasets: datasets },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                cutout: doughnut ? '60%' : undefined,
                plugins: {
                    legend: { display: doughnut || c.series.length > 1, position: 'bottom' },
                    tooltip: { callbacks: { label: function (ctx) { var v = ctx.parsed.y !== undefined ? ctx.parsed.y : ctx.parsed; return (doughnut ? ctx.label : ctx.dataset.label + ' (' + ctx.label + ')') + ': ' + (c.money ? money(v) : v); } } }
                },
                scales: doughnut ? {} : {
                    x: { stacked: !!c.stacked, grid: { display: false } },
                    y: { stacked: !!c.stacked, beginAtZero: true, ticks: { precision: 0, callback: c.money ? function (v) { return money(v); } : undefined } }
                }
            }
        });
    });
})();
