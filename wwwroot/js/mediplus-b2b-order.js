(function () {
    const table = document.getElementById('b2bTable');
    if (!table) return;

    const search = document.getElementById('b2bSearch');
    const supplierFilter = document.getElementById('b2bSupplier');
    const cartList = document.getElementById('b2bCartList');
    const cartEmpty = document.getElementById('b2bCartEmpty');
    const totalEl = document.getElementById('b2bTotal');
    const submit = document.getElementById('b2bSubmit');
    const feedback = document.getElementById('b2bFeedback');
    const warning = document.getElementById('b2bSupplierWarning');
    const address = document.getElementById('b2bAddress');
    const notes = document.getElementById('b2bNotes');

    const cart = [];
    let supplierId = null;
    let supplierName = null;

    function money(v) { return '৳ ' + Number(v || 0).toFixed(2); }

    function say(cls, text) {
        feedback.className = 'form-text mt-2 ' + cls;
        feedback.textContent = text;
    }

    function render() {
        cartList.innerHTML = '';
        if (!cart.length) {
            cartEmpty.classList.remove('d-none');
            cartList.classList.add('d-none');
            submit.disabled = true;
            totalEl.textContent = money(0);
            supplierId = null;
            supplierName = null;
            warning.classList.add('d-none');
            table.querySelectorAll('tr').forEach(function (r) { r.classList.remove('is-selected'); });
            return;
        }

        cartEmpty.classList.add('d-none');
        cartList.classList.remove('d-none');

        var total = 0;
        cart.forEach(function (line, index) {
            total += line.qty * line.price;
            var li = document.createElement('li');
            li.className = 'list-group-item d-flex justify-content-between align-items-center px-0';
            li.innerHTML = '<span><span class="fw-semibold">' + line.brand + '</span>'
                + '<br><span class="text-muted">' + line.qty + ' × ' + money(line.price) + '</span></span>'
                + '<button type="button" class="btn btn-sm btn-link text-danger p-0 b2b-remove" data-index="' + index + '">'
                + '<i class="bi bi-x-circle"></i></button>';
            cartList.appendChild(li);
        });

        totalEl.textContent = money(total);
        submit.disabled = !address.value.trim();
        warning.classList.toggle('d-none', true);

        table.querySelectorAll('tr').forEach(function (row) {
            var inCart = cart.some(function (l) { return l.batch === row.dataset.batch; });
            row.classList.toggle('is-selected', inCart);
        });
    }

    cartList.addEventListener('click', function (event) {
        var btn = event.target.closest('.b2b-remove');
        if (!btn) return;
        cart.splice(Number(btn.dataset.index), 1);
        render();
    });

    table.addEventListener('click', function (event) {
        var btn = event.target.closest('.b2b-add');
        if (!btn) return;

        var row = btn.closest('tr');
        var qty = parseInt(row.querySelector('.b2b-qty').value, 10);
        var stock = parseInt(row.dataset.stock, 10);

        if (!qty || qty < 1) { say('text-danger', 'Enter the quantity you want.'); return; }
        if (qty > stock) { say('text-danger', 'Only ' + stock + ' units are available in this batch.'); return; }

        if (supplierId && supplierId !== row.dataset.supplier) {
            if (!confirm('Your basket holds stock from "' + supplierName + '". Clear it and order from '
                + row.dataset.supplierName + ' instead?')) {
                return;
            }
            cart.length = 0;
        }

        supplierId = row.dataset.supplier;
        supplierName = row.dataset.supplierName;

        var existing = cart.filter(function (l) { return l.batch === row.dataset.batch; })[0];
        if (existing) {
            existing.qty = qty;
        } else {
            cart.push({
                batch: row.dataset.batch,
                medicine: row.dataset.medicine,
                brand: row.dataset.brand,
                price: parseFloat(row.dataset.price),
                qty: qty
            });
        }

        render();
        say('text-muted', 'Basket holds ' + supplierName + ' stock.');
    });

    address.addEventListener('input', render);

    function applyFilters() {
        var query = search.value.trim().toLowerCase();
        var supplier = supplierFilter.value;

        table.querySelectorAll('tr').forEach(function (row) {
            if (!row.dataset.batch) return;
            var haystack = (row.dataset.brand + ' ' + row.children[0].textContent).toLowerCase();
            var matchesText = !query || haystack.indexOf(query) !== -1;
            var matchesSupplier = !supplier || row.dataset.supplierName === supplier;
            row.classList.toggle('d-none', !(matchesText && matchesSupplier));
        });
    }

    search.addEventListener('input', applyFilters);
    supplierFilter.addEventListener('change', applyFilters);

    submit.addEventListener('click', function () {
        if (!cart.length || !supplierId) return;

        var payload = {
            purchaserPharmacyId: '00000000-0000-0000-0000-000000000000',
            supplierPharmacyId: supplierId,
            shippingAddress: address.value.trim(),
            notes: notes.value.trim() || null,
            items: cart.map(function (line) {
                return {
                    medicineId: line.medicine,
                    batchId: line.batch,
                    quantity: line.qty,
                    unitPrice: line.price
                };
            })
        };

        submit.disabled = true;
        submit.innerHTML = '<span class="spinner-border spinner-border-sm me-2"></span>Placing order…';

        fetch('/MediPlusB2B/CreateB2BOrder', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || ''
            },
            body: JSON.stringify(payload)
        })
            .then(function (r) { return r.json().then(function (d) { return { ok: r.ok, d: d }; }); })
            .then(function (res) {
                if (!res.ok || !res.d.success) {
                    say('text-danger', res.d.message || 'The partner could not accept this order.');
                    return;
                }
                say('text-success', res.d.message + ' Order id: ' + String(res.d.orderId).slice(0, 8));
                cart.length = 0;
                notes.value = '';
                render();
            })
            .catch(function () {
                say('text-danger', 'Network error — the order was not placed.');
            })
            .finally(function () {
                submit.innerHTML = '<i class="bi bi-send me-1"></i>Place wholesale order';
                render();
            });
    });
})();
