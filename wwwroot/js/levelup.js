/* Additive helpers for modal focus management. Does not touch `window.levelUpTheme`. */
(function () {
    var stack = [];

    document.addEventListener('keydown', function (e) {
        var target = e.target;
        if (e.key !== 'Enter' || e.shiftKey || e.isComposing || e.defaultPrevented
            || !target || !target.matches || !target.matches('textarea[data-enter-to-submit]')) return;
        if (!target.form) return;
        e.preventDefault();
        target.form.requestSubmit();
    });

    function focusables(el) {
        if (!el) return [];
        var sel = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
        return Array.prototype.slice.call(el.querySelectorAll(sel)).filter(function (n) {
            return n.offsetParent !== null || n === document.activeElement;
        });
    }

    function trapTab(e, el) {
        if (e.key !== 'Tab') return;
        var f = focusables(el);
        if (f.length === 0) { e.preventDefault(); return; }
        var first = f[0], last = f[f.length - 1];
        if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
        else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
    }

    window.levelUpModal = {
        open: function (el) {
            if (!el) return;
            var trigger = document.activeElement;
            var handler = function (e) { trapTab(e, el); };
            el.__levelUpTrap = handler;
            el.addEventListener('keydown', handler);
            stack.push({ el: el, trigger: trigger });
            var f = focusables(el);
            if (f.length > 0) { f[0].focus(); }
            else { el.setAttribute('tabindex', '-1'); el.focus(); }
        },
        close: function () {
            var s = stack.pop();
            if (s && s.el && s.el.__levelUpTrap) {
                s.el.removeEventListener('keydown', s.el.__levelUpTrap);
                s.el.__levelUpTrap = null;
            }
            if (s && s.trigger && typeof s.trigger.focus === 'function') {
                try { s.trigger.focus(); } catch (e) { }
            }
        }
    };
})();
