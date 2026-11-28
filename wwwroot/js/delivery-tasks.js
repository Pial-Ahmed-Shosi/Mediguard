/* ==========================================================================
   MediGuard - Rider portal
   Drives the dispatch board, COD settlement ledger and history log.
   Every DOM lookup is optional so the script degrades instead of throwing.
   ========================================================================== */
(function () {
    'use strict';

    var activeList = document.getElementById('rpActiveList');
    var historyList = document.getElementById('rpHistoryList');

    // Nothing on this page is ours: bail out quietly.
    if (!activeList && !historyList) return;

    var codRows = document.getElementById('rpCodRows');
    var codTotal = document.getElementById('rpCodTotal');
    var codCopy = document.getElementById('rpCodCopy');

    var statActive = document.getElementById('rpStatActive');
    var statCod = document.getElementById('rpStatCod');
    var statCompleted = document.getElementById('rpStatCompleted');
    var statCollected = document.getElementById('rpStatCollected');

    var historyChips = document.getElementById('rpHistoryChips');

    var state = {
        active: null,
        done: null,
        cancelled: null,
        historyFilter: 'DONE'
    };

    // ---------------------------------------------------------------- helpers
    function esc(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    }

    function money(value) {
        var n = Number(value || 0);
        return '৳ ' + n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function digits(phone) {
        return String(phone || '').replace(/[^0-9+]/g, '');
    }

    function ago(minutes) {
        if (minutes == null) return '';
        var m = Number(minutes);
        if (!isFinite(m) || m < 0) return '';
        if (m < 1) return 'just now';
        if (m < 60) return m + (m === 1 ? ' min ago' : ' mins ago');
        var h = Math.floor(m / 60);
        if (h < 24) return h + (h === 1 ? ' hour ago' : ' hours ago');
        var d = Math.floor(h / 24);
        return d + (d === 1 ? ' day ago' : ' days ago');
    }

    function token() {
        return window.MEDIGUARD_RIDER_TOKEN || window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || '';
    }

    function todayStart() {
        var d = new Date();
        d.setHours(0, 0, 0, 0);
        return d.getTime();
    }

    // ---------------------------------------------------------------- fetch
    function fetchBucket(filter) {
        return fetch('/Deliveryman/GetMyDeliveries?statusFilter=' + encodeURIComponent(filter), {
            headers: { 'Accept': 'application/json' },
            credentials: 'same-origin'
        })
            .then(function (response) {
                if (!response.ok) throw new Error('HTTP ' + response.status);
                return response.json();
            })
            .then(function (payload) {
                return (payload && payload.success && Array.isArray(payload.data)) ? payload.data : [];
            });
    }

    function loadAll() {
        var requests = [
            fetchBucket('PENDING').then(function (rows) { state.active = rows; renderActive(); })
        ];

        // History and the COD ledger share one round trip each, but neither is
        // allowed to block the dispatch board.
        requests.push(fetchBucket('DONE').then(function (rows) { state.done = rows; renderHistory(); renderCounters(); })
            .catch(function () { state.done = []; renderHistory(); }));

        requests.push(fetchBucket('CANCELLED').then(function (rows) { state.cancelled = rows; renderHistory(); })
            .catch(function () { state.cancelled = []; renderHistory(); }));

        return Promise.all(requests);
    }

    // ---------------------------------------------------------------- renderers
    function renderError(message) {
        var html = '<div class="rp-error"><i class="bi bi-exclamation-triangle-fill"></i><span>'
            + esc(message) + '</span></div>';
        if (activeList) activeList.innerHTML = html;
    }

    function emptyState(icon, title, hint) {
        return '<div class="rp-empty"><i class="bi ' + icon + '"></i><b>' + esc(title) + '</b>'
            + '<span>' + esc(hint) + '</span></div>';
    }

    function stepsHtml(stepIndex, isCancelled) {
        var order = ['Assigned', 'Picked up', 'In transit', 'Delivered'];
        var html = '<ol class="rp-steps">';

        for (var i = 0; i < order.length; i++) {
            var position = i + 1;
            var cls = 'rp-step';

            if (isCancelled) {
                cls += position === 1 ? ' is-cancelled' : '';
            } else if (position < stepIndex) {
                cls += ' is-done';
            } else if (position === stepIndex) {
                cls += ' is-current';
            }

            var dot = (position < stepIndex && !isCancelled)
                ? '<i class="bi bi-check-lg"></i>'
                : String(position);

            html += '<li class="' + cls + '" title="' + esc(order[i]) + '">'
                + '<span class="rp-dot">' + dot + '</span>'
                + (position < order.length ? '<span class="rp-step-line"></span>' : '')
                + '</li>';
        }

        return html + '</ol>';
    }

    function codPill(d) {
        if (!d.isCashOnDelivery) {
            return '<span class="rp-cod-pill is-settled">'
                + '<i class="bi bi-credit-card"></i> Prepaid ' + esc(d.paymentMethod || '') + '</span>';
        }

        if (Number(d.amountDue) <= 0) {
            return '<span class="rp-cod-pill is-settled"><i class="bi bi-check2-circle"></i> COD settled</span>';
        }

        return '<span class="rp-cod-pill"><i class="bi bi-cash-coin"></i> COD pending: ' + money(d.amountDue) + '</span>';
    }

    function branchLabel(d) {
        var name = d.pharmacyName || 'Branch';
        return d.pharmacyCity ? name + ' (' + d.pharmacyCity + ')' : name;
    }

    function itemsHtml(d) {
        var items = d.items || [];
        if (!items.length) return '';

        return '<div class="rp-items">' + items.map(function (item) {
            return '<span class="rp-item">' + esc(item.medicineName)
                + ' <b>&times;' + Number(item.quantity || 0) + '</b></span>';
        }).join('') + '</div>';
    }

    function infoTiles(d) {
        var phone = digits(d.recipientPhone);

        return '<div class="rp-info-grid">'
            + '<div class="rp-info">'
            + '<span class="rp-info-icon"><i class="bi bi-person"></i></span>'
            + '<span class="rp-info-body"><span class="rp-info-label">Customer</span>'
            + '<span class="rp-info-main">' + esc(d.recipientName || 'Walk-in customer') + '</span>'
            + '<span class="rp-info-sub">' + esc(phone || 'No phone on file') + '</span></span>'
            + '</div>'
            + '<div class="rp-info">'
            + '<span class="rp-info-icon"><i class="bi bi-shop"></i></span>'
            + '<span class="rp-info-body"><span class="rp-info-label">Pickup branch</span>'
            + '<span class="rp-info-main">' + esc(d.pharmacyName || 'Branch not set') + '</span>'
            + '<span class="rp-info-sub">' + esc(d.pharmacyAddress || d.pharmacyCity || 'Address not recorded') + '</span></span>'
            + '</div>'
            + '<div class="rp-info">'
            + '<span class="rp-info-icon"><i class="bi bi-geo-alt"></i></span>'
            + '<span class="rp-info-body"><span class="rp-info-label">Delivery destination</span>'
            + '<span class="rp-info-main">' + esc(d.shippingAddress || 'Address not provided') + '</span>'
            + '<span class="rp-info-sub">' + esc(d.orderType || 'B2C') + ' &middot; ' + money(d.totalAmount) + '</span></span>'
            + '</div>'
            + '</div>';
    }

    function activeActions(d) {
        var phone = digits(d.recipientPhone);
        var buttons = '';

        if (phone) {
            buttons += '<a class="rp-btn" href="tel:' + esc(phone) + '"><i class="bi bi-telephone"></i> Call customer</a>';
        }

        buttons += '<button type="button" class="rp-btn" data-act="GEOF" data-id="' + esc(d.deliveryId) + '">'
            + '<i class="bi bi-signpost-split"></i> Open GPS route</button>';

        buttons += '<button type="button" class="rp-btn is-danger" data-act="CANCEL" data-id="' + esc(d.deliveryId) + '">'
            + '<i class="bi bi-x-circle"></i> Cancel</button>';

        return '<div class="rp-foot-actions">' + buttons + '</div>';
    }

    function primaryAction(d) {
        if (!d.nextStatus) return '';

        return '<button type="button" class="rp-btn is-primary" data-act="' + esc(d.nextStatus)
            + '" data-id="' + esc(d.deliveryId) + '">'
            + esc(d.nextActionLabel || 'Advance') + ' <i class="bi bi-arrow-right"></i></button>';
    }

    function activeCard(d) {
        var minutes = ago(d.assignedMinutesAgo);
        var orderNo = d.orderNumber || String(d.orderId || '').slice(0, 8).toUpperCase();

        return '<article class="rp-order">'
            + '<div class="rp-order-head">'
            + '<span class="rp-order-no">' + esc(orderNo) + '</span>'
            + (minutes ? '<span class="rp-order-ago"><i class="bi bi-clock"></i> Assigned ' + esc(minutes) + '</span>' : '')
            + '<span class="rp-branch-pill"><i class="bi bi-shop"></i> ' + esc(branchLabel(d)) + '</span>'
            + codPill(d)
            + '</div>'
            + infoTiles(d)
            + stepsHtml(Number(d.stepIndex || 1), false)
            + itemsHtml(d)
            + '<div class="rp-order-foot">'
            + activeActions(d)
            + primaryAction(d)
            + '</div>'
            + '</article>';
    }

    function historyCard(d) {
        var closed = d.completedAt ? new Date(d.completedAt) : null;
        var when = closed && !isNaN(closed.getTime()) ? closed.toLocaleString() : '';
        var isCancelled = String(d.status || '').toUpperCase() === 'CANCELLED';

        var statusPill = isCancelled
            ? '<span class="rp-status-pill is-cancelled"><i class="bi bi-x-circle"></i> Cancelled</span>'
            : '<span class="rp-status-pill is-done"><i class="bi bi-check2-circle"></i> Delivered</span>';

        var orderNo = d.orderNumber || String(d.orderId || '').slice(0, 8).toUpperCase();

        return '<article class="rp-order">'
            + '<div class="rp-order-head">'
            + '<span class="rp-order-no">' + esc(orderNo) + '</span>'
            + (when ? '<span class="rp-order-ago"><i class="bi bi-clock-history"></i> ' + esc(when) + '</span>' : '')
            + '<span class="rp-branch-pill"><i class="bi bi-shop"></i> ' + esc(branchLabel(d)) + '</span>'
            + statusPill
            + '<span class="rp-cod-pill is-settled">' + money(d.totalAmount) + '</span>'
            + '</div>'
            + infoTiles(d)
            + (isCancelled && d.cancellationReason
                ? '<div class="rp-error"><i class="bi bi-info-circle"></i><span>' + esc(d.cancellationReason) + '</span></div>'
                : '')
            + '</article>';
    }

    // ---------------------------------------------------------------- panels
    function renderActive() {
        if (!activeList) return;

        var rows = state.active || [];

        activeList.innerHTML = rows.length
            ? rows.map(activeCard).join('')
            : emptyState('bi-inbox', 'No active dispatches',
                'New orders assigned to you by the branch will appear here.');

        renderCounters();
        renderCod();
    }

    function renderHistory() {
        if (!historyList) return;

        var source = state.historyFilter === 'CANCELLED' ? state.cancelled : state.done;

        if (source === null) {
            historyList.innerHTML = '<div class="rp-skel"></div>';
            return;
        }

        historyList.innerHTML = source.length
            ? source.map(historyCard).join('')
            : emptyState('bi-clock-history',
                state.historyFilter === 'CANCELLED' ? 'Nothing cancelled' : 'Nothing delivered yet',
                state.historyFilter === 'CANCELLED'
                    ? 'Cancelled dispatches are archived here with their reason.'
                    : 'Completed hand-overs will be archived here.');
    }

    function renderCounters() {
        var active = state.active || [];

        if (statActive) statActive.textContent = String(active.length);

        var codHeld = active.reduce(function (sum, d) { return sum + Number(d.amountDue || 0); }, 0);
        if (statCod) statCod.textContent = money(codHeld);

        var done = state.done;
        if (done && (statCompleted || statCollected)) {
            var startOfDay = todayStart();
            var closedToday = done.filter(function (d) {
                if (!d.completedAt) return false;
                var t = new Date(d.completedAt).getTime();
                return !isNaN(t) && t >= startOfDay;
            });

            if (statCompleted) statCompleted.textContent = String(closedToday.length);

            if (statCollected) {
                var collected = closedToday.reduce(function (sum, d) {
                    return sum + Number(d.totalAmount || 0);
                }, 0);
                statCollected.textContent = money(collected);
            }
        }

        var badges = document.querySelectorAll('[data-rp-count="active"]');
        for (var i = 0; i < badges.length; i++) {
            badges[i].textContent = String(active.length);
        }
    }

    function renderCod() {
        if (!codRows) return;

        var rows = (state.active || []).filter(function (d) {
            return d.isCashOnDelivery && Number(d.amountDue) > 0;
        });

        if (!rows.length) {
            codRows.innerHTML = '<tr><td colspan="4" class="py-3">'
                + '<span class="rp-foot-note"><i class="bi bi-check2-circle"></i> '
                + 'No cash to collect. Every open order is prepaid.</span></td></tr>';
        } else {
            codRows.innerHTML = rows.map(function (d) {
                var orderNo = d.orderNumber || String(d.orderId || '').slice(0, 8).toUpperCase();
                return '<tr>'
                    + '<td class="is-mono">#' + esc(orderNo) + '</td>'
                    + '<td>' + esc(d.recipientName || 'Walk-in customer') + '</td>'
                    + '<td><span class="rp-status-pill is-live">' + esc(d.step || 'ASSIGNED') + '</span></td>'
                    + '<td class="is-amount">' + money(d.amountDue) + '</td>'
                    + '</tr>';
            }).join('');
        }

        var total = rows.reduce(function (sum, d) { return sum + Number(d.amountDue || 0); }, 0);
        if (codTotal) codTotal.textContent = money(total);
    }

    // ---------------------------------------------------------------- actions
    function updateStatus(deliveryId, newStatus, reason) {
        return fetch('/Deliveryman/UpdateStatus', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': token()
            },
            credentials: 'same-origin',
            body: JSON.stringify({
                deliveryId: deliveryId,
                newStatus: newStatus,
                cancellationReason: reason || null
            })
        })
            .then(function (response) {
                return response.json()
                    .catch(function () { return {}; })
                    .then(function (body) { return { ok: response.ok, body: body }; });
            })
            .then(function (result) {
                if (!result.ok || !result.body.success) {
                    throw new Error(result.body.message || 'The status update was rejected.');
                }

                return loadAll();
            });
    }

    function handleAction(button) {
        var id = button.getAttribute('data-id');
        var act = button.getAttribute('data-act');

        if (!id || !act) return;

        if (act === 'GEOF') {
            var task = (state.active || []).filter(function (d) { return d.deliveryId === id; })[0];
            var address = task ? (task.shippingAddress || task.pharmacyAddress || '') : '';
            window.open('https://www.google.com/maps/search/?api=1&query=' + encodeURIComponent(address), '_blank');
            return;
        }

        if (act === 'CANCEL') {
            var reason = window.prompt('Why is this delivery being cancelled?');
            if (!reason) return;
            button.disabled = true;
            updateStatus(id, 'CANCELLED', reason)
                .catch(function (error) { window.alert(error.message); })
                .then(function () { button.disabled = false; });
            return;
        }

        var confirmation = act === 'DONE'
            ? 'Confirm the customer received this order?'
            : null;

        if (confirmation && !window.confirm(confirmation)) return;

        button.disabled = true;
        updateStatus(id, act)
            .catch(function (error) { window.alert(error.message); })
            .then(function () { button.disabled = false; });
    }

    function copySettlement() {
        var rows = (state.active || []).filter(function (d) {
            return d.isCashOnDelivery && Number(d.amountDue) > 0;
        });

        var lines = rows.map(function (d) {
            var orderNo = d.orderNumber || String(d.orderId || '').slice(0, 8).toUpperCase();
            return '#' + orderNo + ' - ' + (d.recipientName || 'Customer') + ' - ' + money(d.amountDue);
        });

        var total = rows.reduce(function (sum, d) { return sum + Number(d.amountDue || 0); }, 0);
        var report = 'Cash on delivery to hand over'
            + (lines.length ? '\n' + lines.join('\n') : '\nNo open cash orders')
            + '\nTotal: ' + money(total);

        if (!navigator.clipboard) {
            window.alert(report);
            return;
        }

        navigator.clipboard.writeText(report).then(function () {
            if (!codCopy) return;
            var original = codCopy.innerHTML;
            codCopy.innerHTML = '<i class="bi bi-check2-all"></i> Copied';
            window.setTimeout(function () { codCopy.innerHTML = original; }, 1800);
        });
    }

    // ---------------------------------------------------------------- wiring
    if (activeList) {
        activeList.addEventListener('click', function (event) {
            var button = event.target.closest('button[data-act]');
            if (button) handleAction(button);
        });
    }

    if (codCopy) {
        codCopy.addEventListener('click', copySettlement);
    }

    if (historyChips) {
        historyChips.addEventListener('click', function (event) {
            var chip = event.target.closest('[data-rp-history]');
            if (!chip) return;

            var chips = historyChips.querySelectorAll('[data-rp-history]');
            for (var i = 0; i < chips.length; i++) {
                chips[i].classList.toggle('is-active', chips[i] === chip);
            }

            state.historyFilter = chip.getAttribute('data-rp-history');
            renderHistory();
        });
    }

    // Both the rail and the tab strip drive the same panel set.
    var switchers = document.querySelectorAll('[data-rp-tab]');
    for (var s = 0; s < switchers.length; s++) {
        switchers[s].addEventListener('click', function () {
            var target = this.getAttribute('data-rp-tab');

            var others = document.querySelectorAll('[data-rp-tab]');
            for (var i = 0; i < others.length; i++) {
                others[i].classList.toggle('is-active', others[i].getAttribute('data-rp-tab') === target);
            }

            var panels = document.querySelectorAll('[data-rp-panel]');
            for (var p = 0; p < panels.length; p++) {
                panels[p].classList.toggle('is-active', panels[p].getAttribute('data-rp-panel') === target);
            }

            window.scrollTo({ top: 0, behavior: 'auto' });
        });
    }

    loadAll().catch(function () {
        renderError('Could not load your dispatches. Check your connection and reload the page.');
    });
})();
