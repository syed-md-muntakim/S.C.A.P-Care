// Mobile sidebar: the header button opens it, the backdrop / Esc / a link click closes it.
(function () {
    var btn = document.getElementById('sidebarToggle');
    var bar = document.getElementById('appSidebar');
    var back = document.getElementById('sidebarBackdrop');
    if (!bar) return;

    function set(open) {
        bar.classList.toggle('open', open);
        if (back) back.classList.toggle('show', open);
    }
    if (btn) btn.addEventListener('click', function () { set(!bar.classList.contains('open')); });
    if (back) back.addEventListener('click', function () { set(false); });
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape') set(false); });
    bar.querySelectorAll('a').forEach(function (a) { a.addEventListener('click', function () { set(false); }); });
})();
