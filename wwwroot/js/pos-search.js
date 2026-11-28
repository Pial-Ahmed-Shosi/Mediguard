/* ------------------------------------------------------------------
 * MediGuard POS counter — live search, cart management and AJAX checkout.
 * Talks to /POS/SearchMedicines (GET JSON) and /POS/Checkout (POST JSON).
 * ------------------------------------------------------------------ */
(function () {
    'use strict';

    const TAX_RATE = 0.05; // mirrors POSService.TaxRate on the server

    const searchInput = document.getElementById('posSearchInput');
    const resultsGrid = document.getElementById('posResultsGrid');
    const cartItemsContainer = document.getElementById('cartItemsContainer');
    const emptyCartMsg = document.getElementById('emptyCartMsg');
    const cartSubtotalEl = document.getElementById('cartSubtotal');
    const cartTaxEl = document.getElementById('cartTax');
    const cartTotalEl = document.getElementById('cartTotalAmount');
    const btnCheckout = document.getElementById('btnCheckout');
    const btnClearCart = document.getElementById('btnClearCart');
    const checkoutErrorBox = document.getElementById('checkoutError');
    const payMethodButtons = document.querySelectorAll('[data-pay-method]');

    // medicineId -> { product, quantity }
    const cart = new Map();
    let paymentMethod = 'CASH';
    let checkingOut = false;

    // --- 1. Keyboard Shortcuts -------------------------------------------------
    document.addEventListener('keydown', function (e) {
        if (e.key === 'F2') {
            e.preventDefault();
            searchInput.focus();
        } else if (e.key === 'F8') {
            e.preventDefault();
            btnCheckout.click();
        } else if (e.key === 'Escape' && cart.size > 0 && !checkingOut) {
            e.preventDefault();
            clearCart();
        }
    });

    // --- 2. Barcode Scanner / Search ------------------------------------------
    // Scanners type rapidly and finish with Enter (key 13): treat that as a scan.
    searchInput.addEventListener('keydown', function (e) {
        if (e.key === 'Enter') {
            e.preventDefault();
            const query = searchInput.value.trim();
            if (query.length > 0) {
                runSearch(query, true /* fromScan */);
            }
        }
    });

    let searchTimeout;
    searchInput.addEventListener('input', function () {
        clearTimeout(searchTimeout);
        const query = searchInput.value.trim();
        searchTimeout = setTimeout(() => {
            if (query.length > 0) {
                runSearch(query, false);
            } else {
                resultsGrid.innerHTML = '';
            }
        }, 300);
    });

    async function runSearch(query, fromScan) {
        try {
            const res = await fetch(`/POS/SearchMedicines?term=${encodeURIComponent(query)}`, {
                headers: { 'Accept': 'application/json' }
            });
            if (!res.ok) throw new Error(`Search failed (${res.status})`);
            const items = await res.json();

            // Barcode scan with an exact single match: add straight to the cart.
            if (fromScan) {
                const exact = items.filter(i => i.barcode && i.barcode.toLowerCase() === query.toLowerCase());
                if (exact.length === 1) {
                    addToCart(exact[0]);
                    searchInput.value = '';
                    resultsGrid.innerHTML = '';
                    return;
                }
            }
            renderResultsGrid(items);
        } catch (err) {
            resultsGrid.innerHTML = '<div class="text-danger p-3">Search failed. Please try again.</div>';
            console.error(err);
        }
    }

    // --- 3. Product Grid -------------------------------------------------------
    function renderResultsGrid(items) {
        if (!items || items.length === 0) {
            resultsGrid.innerHTML = '<div class="text-muted p-3">No medicines found.</div>';
            return;
        }

        resultsGrid.innerHTML = items.map(item => {
            const inCart = cart.get(item.medicineId);
            const remaining = item.availableStock - (inCart ? inCart.quantity : 0);
            const isOutOfStock = remaining <= 0;
            const cardClass = isOutOfStock ? 'product-card out-of-stock' : 'product-card';
            const rxBadge = item.requiresPrescription ? '<span class="indicator-badge badge-rx">Rx</span>' : '';
            const stockBadge = isOutOfStock
                ? '<span class="badge bg-secondary mb-2">Out of Stock</span>'
                : `<span class="badge bg-success bg-opacity-10 text-success mb-2">Stock: ${remaining}</span>`;

            return `
                <div class="${cardClass}" data-medicine-id="${item.medicineId}">
                    ${rxBadge}
                    <div class="brand-name">${escapeHtml(item.brandName)}</div>
                    <div class="generic-name">${escapeHtml(item.genericName)}</div>
                    ${stockBadge}
                    <div class="price-stock">
                        <span class="unit-price">৳${Number(item.unitPrice).toFixed(2)}</span>
                        <small class="text-muted">/ ${escapeHtml(item.unit || 'unit')}</small>
                    </div>
                </div>`;
        }).join('');

        resultsGrid.querySelectorAll('.product-card').forEach(card => {
            card.addEventListener('click', function () {
                const id = this.dataset.medicineId;
                const item = items.find(i => i.medicineId === id);
                if (item && item.availableStock > cartQuantity(id)) {
                    addToCart(item);
                }
            });
        });
    }

    // --- 4. Cart ---------------------------------------------------------------
    function cartQuantity(medicineId) {
        const line = cart.get(medicineId);
        return line ? line.quantity : 0;
    }

    function addToCart(product) {
        const existing = cart.get(product.medicineId);
        if (existing) {
            if (existing.quantity >= product.availableStock) {
                showCheckoutError(`Only ${product.availableStock} unit(s) of ${product.brandName} are in stock.`);
                return;
            }
            existing.quantity += 1;
        } else {
            cart.set(product.medicineId, { product: product, quantity: 1 });
        }
        hideCheckoutError();
        renderCart();
        searchInput.value = '';
        searchInput.focus();
    }

    function changeQuantity(medicineId, delta) {
        const line = cart.get(medicineId);
        if (!line) return;
        line.quantity += delta;
        if (line.quantity <= 0) {
            cart.delete(medicineId);
        } else if (line.quantity > line.product.availableStock) {
            line.quantity = line.product.availableStock;
            showCheckoutError(`Stock limit reached for ${line.product.brandName}.`);
        } else {
            hideCheckoutError();
        }
        renderCart();
    }

    function removeLine(medicineId) {
        cart.delete(medicineId);
        renderCart();
    }

    function renderCart() {
        const lines = Array.from(cart.values());

        if (lines.length === 0) {
            cartItemsContainer.innerHTML = '';
            cartItemsContainer.appendChild(emptyCartMsg);
            emptyCartMsg.style.display = 'block';
        } else {
            emptyCartMsg.style.display = 'none';
            cartItemsContainer.innerHTML = lines.map(line => `
                <div class="cart-line" data-medicine-id="${line.product.medicineId}">
                    <div class="cart-line-info">
                        <div class="cart-line-name">${escapeHtml(line.product.brandName)}</div>
                        <div class="cart-line-sub">${escapeHtml(line.product.genericName)} · ৳${Number(line.product.unitPrice).toFixed(2)}</div>
                    </div>
                    <div class="cart-line-qty">
                        <button type="button" class="qty-btn" data-action="dec" title="Decrease">−</button>
                        <span class="qty-value">${line.quantity}</span>
                        <button type="button" class="qty-btn" data-action="inc" title="Increase" ${line.quantity >= line.product.availableStock ? 'disabled' : ''}>+</button>
                    </div>
                    <div class="cart-line-total">৳${(line.quantity * Number(line.product.unitPrice)).toFixed(2)}</div>
                    <button type="button" class="btn-remove" data-action="remove" title="Remove"><i class="bi bi-x-lg"></i></button>
                </div>`).join('');

            cartItemsContainer.querySelectorAll('.cart-line').forEach(row => {
                const id = row.dataset.medicineId;
                row.querySelector('[data-action="dec"]').addEventListener('click', () => changeQuantity(id, -1));
                row.querySelector('[data-action="inc"]').addEventListener('click', () => changeQuantity(id, +1));
                row.querySelector('[data-action="remove"]').addEventListener('click', () => removeLine(id));
            });
        }

        // Refresh stock caps shown in the grid without re-hitting the server.
        updateGridAvailability();
        renderTotals();
    }

    function updateGridAvailability() {
        // Totals are recalculated from the cart; the grid gets repainted on next search.
    }

    function cartSubtotal() {
        let subtotal = 0;
        cart.forEach(line => {
            subtotal += Math.round(line.quantity * Number(line.product.unitPrice) * 100) / 100;
        });
        return Math.round(subtotal * 100) / 100;
    }

    function renderTotals() {
        const subtotal = cartSubtotal();
        const tax = Math.round(subtotal * TAX_RATE * 100) / 100;
        const total = Math.round((subtotal + tax) * 100) / 100;

        cartSubtotalEl.textContent = `৳${subtotal.toFixed(2)}`;
        cartTaxEl.textContent = `৳${tax.toFixed(2)}`;
        cartTotalEl.textContent = `৳${total.toFixed(2)}`;

        btnCheckout.disabled = cart.size === 0 || checkingOut;
    }

    function clearCart() {
        if (cart.size === 0) return;
        if (confirm('Are you sure you want to clear the cart?')) {
            cart.clear();
            hideCheckoutError();
            renderCart();
            searchInput.focus();
        }
    }

    // --- 5. Payment method toggle ----------------------------------------------
    payMethodButtons.forEach(btn => {
        btn.addEventListener('click', function () {
            paymentMethod = this.dataset.payMethod;
            payMethodButtons.forEach(b => b.classList.toggle('active', b === this));
        });
    });

    // --- 6. Checkout ---------------------------------------------------------------
    btnCheckout.addEventListener('click', async function () {
        if (cart.size === 0 || checkingOut) return;

        checkingOut = true;
        btnCheckout.disabled = true;
        btnCheckout.textContent = 'Processing…';
        hideCheckoutError();

        const payload = {
            paymentMethod: paymentMethod,
            items: Array.from(cart.values()).map(line => ({
                medicineId: line.product.medicineId,
                quantity: line.quantity
            }))
        };

        try {
            const res = await fetch('/POS/Checkout', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'Accept': 'application/json',
                    'RequestVerificationToken': window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || ''
                },
                body: JSON.stringify(payload)
            });

            let data = null;
            try { data = await res.json(); } catch (_) { /* non-JSON error page */ }

            if (res.ok && data && data.success) {
                window.location.href = `/POS/Receipt/${data.orderId}`;
                return; // keep the button locked while navigating away
            }

            const message = (data && (data.message || (data.errors && data.errors.join(' ')))) ||
                `Checkout failed (HTTP ${res.status}). Please check the cart and try again.`;
            showCheckoutError(message);
        } catch (err) {
            console.error(err);
            showCheckoutError('Network error during checkout. No sale was recorded — please try again.');
        }

        checkingOut = false;
        renderTotals();
        btnCheckout.textContent = 'Pay / Checkout (F8)';
    });

    btnClearCart.addEventListener('click', clearCart);

    // --- 7. Error banner ---------------------------------------------------------
    function showCheckoutError(message) {
        checkoutErrorBox.textContent = message;
        checkoutErrorBox.style.display = 'block';
    }

    function hideCheckoutError() {
        checkoutErrorBox.textContent = '';
        checkoutErrorBox.style.display = 'none';
    }

    function escapeHtml(value) {
        return String(value ?? '')
            .replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
            .replaceAll('"', '&quot;').replaceAll("'", '&#39;');
    }

    // --- Init: focus search and load an empty overview ---------------------------
    searchInput.focus();
    renderCart();
})();
