// Draws every <canvas data-chart="bar|doughnut" data-labels data-values [data-colors]> with Chart.js.
(function () {
    if (!window.Chart) return;
    var style = getComputedStyle(document.body);
    Chart.defaults.color = style.color;
    Chart.defaults.font.family = style.fontFamily;

    document.querySelectorAll('canvas[data-chart]').forEach(function (c) {
        var type = c.getAttribute('data-chart');
        var labels = JSON.parse(c.getAttribute('data-labels'));
        var values = JSON.parse(c.getAttribute('data-values'));
        var colors = JSON.parse(c.getAttribute('data-colors') || '[]');

        new Chart(c, {
            type: type,
            data: { labels: labels, datasets: [{ data: values, backgroundColor: colors.length ? colors : '#5b21b6', borderWidth: 0, borderRadius: type === 'bar' ? 4 : 0 }] },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                cutout: type === 'doughnut' ? '62%' : undefined,
                plugins: { legend: { display: type === 'doughnut', position: 'bottom' } },
                scales: type === 'bar' ? { y: { beginAtZero: true, ticks: { precision: 0 } }, x: { grid: { display: false } } } : {}
            }
        });
    });
})();
