(function () {
    const list = document.getElementById('deliveryList');
    if (!list) return;

    const tabs = document.querySelectorAll('#deliveryTabs [data-status]');
    const statCount = document.getElementById('statCount');
    const statValue = document.getElementById('statValue');
    const btnTotalCash = document.getElementById('btnTotalCash');

    let currentStatus = 'PENDING';
    let cache = [];

    function esc(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    }

    function money(value) {
        return '৳ ' + Number(value || 0).toFixed(2);
    }

    function digits(phone) {
        return String(phone || '').replace(/[^0-9+]/g, '');
    }

    function load() {
        list.innerHTML = '<div class="col-12 text-center py-5 text-muted"><span class="spinner-border spinner-border-sm me-2"></span>Loading your tasks…</div>';

        fetch('/Deliveryman/GetMyDeliveries?statusFilter=' + encodeURIComponent(currentStatus))
            .then(function (r) {
                if (!r.ok) throw new Error('network');
                return r.json();
            })
            .then(function (payload) {
                cache = (payload && payload.success && payload.data) ? payload.data : [];
                render();
            })
            .catch(function () {
                list.innerHTML = '<div class="col-12"><div class="alert alert-danger mb-0">Could not load your tasks. Pull to refresh.</div></div>';
            });
    }

    function render() {
        var total = 0;
        cache.forEach(function (d) { total += Number(d.totalAmount || 0); });
        statCount.textContent = String(cache.length);
        statValue.textContent = money(total);

        if (!cache.length) {
            list.innerHTML = '<div class="col-12 text-center py-5 text-muted">'
                + '<i class="bi bi-inbox display-5"></i>'
                + '<p class="mt-3 mb-0">No ' + esc(currentStatus.toLowerCase()) + ' deliveries right now.</p></div>';
            return;
        }

        list.innerHTML = cache.map(function (d) {
            var phone = digits(d.recipientPhone);
            var items = (d.items || []).map(function (i) {
                return '<li class="small">' + esc(i.medicineName) + ' &times; ' + i.quantity + '</li>';
            }).join('');

            var actions = currentStatus === 'PENDING'
                ? '<button class="btn btn-sm btn-teal-solid" data-act="DONE" data-id="' + esc(d.deliveryId) + '">'
                    + '<i class="bi bi-check2-circle me-1"></i>Mark delivered</button>'
                  + ' <button class="btn btn-sm btn-teal-outline" data-act="GEOF" data-id="' + esc(d.deliveryId) + '">'
                    + '<i class="bi bi-geo-alt me-1"></i>Open map</button>'
                  + ' <button class="btn btn-sm btn-outline-danger" data-act="CANCEL" data-id="' + esc(d.deliveryId) + '">'
                    + '<i class="bi bi-x-circle me-1"></i>Cancel</button>'
                : '<span class="badge bg-light text-dark border">' + esc(d.status) + '</span>'
                  + (d.completedAt ? ' <span class="small text-muted">' + esc(new Date(d.completedAt).toLocaleString()) + '</span>' : '');

            return ''
                + '<div class="col-12 col-lg-6">'
                + '  <div class="card border-0 shadow-sm h-100">'
                + '    <div class="card-body">'
                + '      <div class="d-flex justify-content-between align-items-start mb-2">'
                + '        <div>'
                + '          <span class="badge bg-teal-subtle text-teal me-1">' + esc(d.orderType || 'B2C') + '</span>'
                + '          <span class="small text-muted">' + esc((d.orderId || '').slice(0, 8)) + '</span>'
                + '        </div>'
                + '        <span class="fw-bold text-success">' + money(d.totalAmount) + '</span>'
                + '      </div>'
                + '      <h6 class="fw-bold mb-1">' + esc(d.recipientName) + '</h6>'
                + '      <p class="small text-muted mb-2"><i class="bi bi-geo-alt me-1"></i>' + esc(d.shippingAddress) + '</p>'
                + '      <p class="small text-muted mb-2"><i class="bi bi-hospital me-1"></i>' + esc(d.pharmacyName || 'Branch not set') + '</p>'
                + (items ? '<ul class="mb-3 ps-3">' + items + '</ul>' : '')
                + '      <div class="d-flex flex-wrap gap-2 mb-3">'
                + (phone ? '        <a class="btn btn-sm btn-outline-secondary" href="tel:' + esc(phone) + '"><i class="bi bi-telephone me-1"></i>Call</a>'
                    + '        <a class="btn btn-sm btn-outline-secondary" href="sms:' + esc(phone) + '"><i class="bi bi-chat-dots me-1"></i>SMS</a>' : '')
                + '      </div>'
                + '      <div class="d-flex flex-wrap gap-2 align-items-center">' + actions + '</div>'
                + (d.cancellationReason ? '<p class="small text-danger mt-2 mb-0">' + esc(d.cancellationReason) + '</p>' : '')
                + '    </div>'
                + '  </div>'
                + '</div>';
        }).join('');
    }

    function updateStatus(deliveryId, newStatus, reason) {
        fetch('/Deliveryman/UpdateStatus', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || ''
            },
            body: JSON.stringify({ deliveryId: deliveryId, newStatus: newStatus, cancellationReason: reason || null })
        })
            .then(function (r) { return r.json().then(function (d) { return { ok: r.ok, d: d }; }); })
            .then(function (res) {
                if (!res.ok || !res.d.success) {
                    alert(res.d.message || 'Update failed.');
                    return;
                }
                load();
            })
            .catch(function () { alert('Could not reach the server.'); });
    }

    list.addEventListener('click', function (event) {
        var button = event.target.closest('button[data-act]');
        if (!button) return;
        var id = button.getAttribute('data-id');
        var act = button.getAttribute('data-act');

        if (act === 'DONE') {
            if (confirm('Confirm the customer received this order?')) updateStatus(id, 'DONE');
        } else if (act === 'CANCEL') {
            var reason = prompt('Why is this delivery being cancelled?');
            if (reason) updateStatus(id, 'CANCELLED', reason);
        } else if (act === 'GEOF') {
            var task = cache.filter(function (d) { return d.deliveryId === id; })[0];
            var address = task ? task.shippingAddress : '';
            window.open('https://www.google.com/maps/search/?api=1&query=' + encodeURIComponent(address), '_blank');
        }
    });

    btnTotalCash.addEventListener('click', function () {
        var pending = cache.filter(function (d) { return currentStatus === 'PENDING'; });
        var lines = pending.map(function (d) {
            return (d.orderId || '').slice(0, 8) + ' — ' + d.recipientName + ' — ৳' + Number(d.totalAmount || 0).toFixed(2);
        });
        var total = pending.reduce(function (sum, d) { return sum + Number(d.totalAmount || 0); }, 0);
        var report = 'Cash to hand over (' + currentStatus + ')\n' + lines.join('\n') + '\nTotal: ৳' + total.toFixed(2);

        if (navigator.clipboard) {
            navigator.clipboard.writeText(report).then(function () {
                btnTotalCash.innerHTML = '<i class="bi bi-clipboard-check me-1"></i>Copied';
                setTimeout(function () {
                    btnTotalCash.innerHTML = '<i class="bi bi-cash-stack me-1"></i>Copy cash report';
                }, 1800);
            });
        } else {
            alert(report);
        }
    });

    tabs.forEach(function (tab) {
        tab.addEventListener('click', function () {
            tabs.forEach(function (t) { t.classList.remove('active'); });
            tab.classList.add('active');
            currentStatus = tab.getAttribute('data-status');
            load();
        });
    });

    load();
})();
