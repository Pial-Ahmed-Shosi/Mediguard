(function () {
    const form = document.getElementById('restockForm');
    if (!form) return;

    const feedback = document.getElementById('restockFeedback');
    const button = document.getElementById('btnRestock');
    const batchInput = document.getElementById('restockBatchNumber');
    const table = document.querySelector('table tbody');

    function say(cls, html) {
        feedback.className = 'form-text mt-3 ' + cls;
        feedback.innerHTML = html;
    }

    form.addEventListener('submit', function () {
        const batchNumber = batchInput.value.trim();
        const quantity = parseInt(document.getElementById('restockQuantity').value, 10);

        if (!batchNumber) {
            say('text-danger', 'Batch number is required.');
            return;
        }
        if (!quantity || quantity < 1) {
            say('text-danger', 'Enter how many units to add.');
            return;
        }

        const price = document.getElementById('restockPrice').value;
        const body = new URLSearchParams();
        body.set('BatchNumber', batchNumber);
        body.set('AddQuantity', String(quantity));
        if (price) body.set('SellingPrice', price);
        body.set('__RequestVerificationToken', window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || '');

        button.disabled = true;
        say('text-muted', '<span class="spinner-border spinner-border-sm me-1"></span>Updating stock…');

        fetch('/Inventory/Restock', {
            method: 'POST',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8' },
            body: body.toString()
        })
            .then(function (r) { return r.json().then(function (d) { return { ok: r.ok, d: d }; }); })
            .then(function (res) {
                if (!res.ok || !res.d.success) {
                    say('text-danger', res.d.message || 'Restock failed.');
                    return;
                }
                say('text-success', '<i class="bi bi-check-circle me-1"></i>' + res.d.message);
                form.reset();
                refreshRow(batchNumber, res.d.remainingQuantity);
            })
            .catch(function () {
                say('text-danger', 'Could not reach the server. Try again.');
            })
            .finally(function () { button.disabled = false; });
    });

    // Reflect the new quantity in the matching table row without a full reload.
    function refreshRow(batchNumber, remaining) {
        if (!table) return;
        var badge = null;
        table.querySelectorAll('.badge').forEach(function (b) {
            if (b.textContent.trim().toLowerCase() === batchNumber.toLowerCase()) badge = b;
        });
        if (!badge) { setTimeout(function () { location.reload(); }, 700); return; }

        var row = badge.closest('tr');
        var stockCell = row && row.children[2];
        if (stockCell) {
            var strong = stockCell.querySelector('span');
            if (strong) {
                strong.textContent = String(remaining);
                strong.classList.remove('text-danger', 'text-success');
                strong.classList.add(remaining <= 10 ? 'text-danger' : 'text-success');
            }
        }
    }
})();
