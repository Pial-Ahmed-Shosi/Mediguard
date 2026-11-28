/* Shared cart client: add-to-cart buttons, cart page edits and the navbar badge.
   Used by Views/Storefront and Views/Cart. */
(function () {
    "use strict";

    const endpoints = {
        add: "/Cart/Add",
        setQuantity: "/Cart/SetQuantity",
        remove: "/Cart/Remove",
        clear: "/Cart/Clear",
        count: "/Cart/Count"
    };

    function csrfToken() {
        const field = document.querySelector('input[name="__RequestVerificationToken"]');
        if (field && field.value) return field.value;
        return window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || "";
    }

    async function postJson(url, payload) {
        let response;
        try {
            response = await fetch(url, {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": csrfToken(),
                    "X-Requested-With": "XMLHttpRequest"
                },
                body: JSON.stringify(payload)
            });
        } catch (e) {
            throw new Error("Network problem. Please check your connection and try again.");
        }

        if (response.redirected) {
            throw new Error("Your session has expired. Please sign in again.");
        }

        const data = await response.json().catch(() => null);
        if (!response.ok || !data) {
            throw new Error((data && data.message) || "The cart could not be updated (HTTP " + response.status + ").");
        }
        return data;
    }

    // ---------- Feedback toast ----------
    let toastTimer = null;

    function toast(message, variant) {
        let box = document.getElementById("mg-cart-toast");
        if (!box) {
            box = document.createElement("div");
            box.id = "mg-cart-toast";
            box.setAttribute("role", "status");
            box.setAttribute("aria-live", "polite");
            box.className = "position-fixed bottom-0 end-0 p-3";
            box.style.zIndex = "1090";
            box.innerHTML = '<div class="toast align-items-center border-0 shadow-lg show">' +
                '<div class="d-flex"><div class="toast-body" id="mg-cart-toast-body"></div>' +
                '<button type="button" class="btn-close me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button>' +
                "</div></div>";
            document.body.appendChild(box);
        }

        const inner = box.querySelector(".toast");
        inner.className = "toast align-items-center border-0 shadow-lg show " +
            (variant === "danger" ? "text-bg-danger" : "text-bg-dark");
        box.querySelector("#mg-cart-toast-body").textContent = message;
        box.hidden = false;

        clearTimeout(toastTimer);
        toastTimer = setTimeout(function () { box.hidden = true; }, 4000);
    }

    // ---------- Navbar badge ----------
    function badge() {
        return document.getElementById("cartBadge");
    }

    function paintBadge(count) {
        const el = badge();
        if (!el) return;
        el.textContent = count;
        el.classList.toggle("d-none", !count);
    }

    function applyResult(data) {
        if (typeof data.itemCount === "number") paintBadge(data.itemCount);
        refreshCartTotals(data);
    }

    function money(amount) {
        const node = document.getElementById("cartCurrency");
        const currency = node ? node.value : "৳";
        return currency + " " + amount.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function refreshCartTotals(data) {
        if (!document.getElementById("cartSubtotal")) return;
        if (typeof data.subtotal === "number") document.getElementById("cartSubtotal").textContent = money(data.subtotal);
        if (typeof data.deliveryFee === "number") document.getElementById("cartDelivery").textContent = data.deliveryFee === 0
            ? "Free"
            : money(data.deliveryFee);
        if (typeof data.total === "number") document.getElementById("cartTotal").textContent = money(data.total);
    }

    async function refreshBadge() {
        if (!badge()) return;
        try {
            const response = await fetch(endpoints.count, {
                credentials: "same-origin",
                headers: { "X-Requested-With": "XMLHttpRequest" }
            });
            const data = await response.json();
            if (data && typeof data.itemCount === "number") paintBadge(data.itemCount);
        } catch (e) {
            /* badge stays as rendered */
        }
    }

    // ---------- Operations ----------
    async function add(productId, quantity) {
        const data = await postJson(endpoints.add, { productId: productId, quantity: quantity || 1 });
        applyResult(data);
        if (!data.success) toast(data.message, "danger");
        else toast(data.message);
        return data;
    }

    async function setQuantity(lineId, quantity) {
        const data = await postJson(endpoints.setQuantity, { lineId: lineId, quantity: quantity });
        applyResult(data);
        if (!data.success) toast(data.message, "danger");
        return data;
    }

    async function remove(lineId) {
        const data = await postJson(endpoints.remove, { lineId: lineId });
        applyResult(data);
        if (data.itemCount === 0) {
            window.location.reload();
            return data;
        }
        const row = document.querySelector('[data-line-id="' + lineId + '"]');
        if (row) row.remove();
        toast(data.message);
        return data;
    }

    async function clear() {
        const data = await postJson(endpoints.clear, {});
        applyResult(data);
        window.location.reload();
        return data;
    }

    // ---------- Wiring ----------
    document.addEventListener("click", async function (event) {
        const trigger = event.target.closest("[data-cart-action], .mg-add-to-cart");
        if (!trigger) return;

        if (trigger.classList.contains("mg-add-to-cart")) {
            event.preventDefault();
            if (trigger.disabled) return;
            trigger.disabled = true;
            try {
                const result = await add(trigger.dataset.productId, 1);
                if (result.success && trigger.dataset.requiresPrescription === "true") {
                    toast("This medicine needs a valid prescription. You will be asked to upload it at checkout.", "warning");
                }
            } catch (err) {
                toast(err.message, "danger");
            } finally {
                trigger.disabled = false;
            }
            return;
        }

        const action = trigger.dataset.cartAction;
        const lineId = trigger.dataset.line;
        const row = trigger.closest("[data-line-id]");
        const input = row ? row.querySelector(".cart-qty-input") : null;
        const max = parseInt(trigger.dataset.max || "0", 10);

        try {
            if (action === "increase" || action === "decrease") {
                const current = parseInt(input ? input.value : "1", 10) || 1;
                const next = action === "increase" ? current + 1 : current - 1;
                if (next < 1) { await remove(lineId); return; }
                if (max && next > max) { toast("That is all the stock available for this item.", "danger"); return; }
                const data = await setQuantity(lineId, next);
                if (data.success) {
                    if (input) input.value = next;
                    const lineTotal = row.querySelector(".cart-line-total");
                    if (lineTotal) {
                        lineTotal.textContent = "৳ " + (parseFloat(trigger.dataset.unitPrice || "0") * next)
                            .toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
                    }
                }
            } else if (action === "remove") {
                await remove(lineId);
            } else if (action === "clear") {
                if (!confirm("Remove every item from your cart?")) return;
                await clear();
            }
        } catch (err) {
            toast(err.message, "danger");
        }
    });

    document.addEventListener("change", async function (event) {
        const input = event.target;
        if (!input.classList || !input.classList.contains("cart-qty-input")) return;
        const row = input.closest("[data-line-id]");
        const max = parseInt(input.dataset.max || "0", 10);
        let value = parseInt(input.value, 10);
        if (isNaN(value) || value < 1) value = 1;
        if (max && value > max) value = max;
        try {
            const data = await setQuantity(row.dataset.lineId, value);
            input.value = value;
            if (!data.success) toast(data.message, "danger");
        } catch (err) {
            toast(err.message, "danger");
        }
    });

    document.addEventListener("DOMContentLoaded", refreshBadge);

    window.MediGuardCart = {
        add: add,
        setQuantity: setQuantity,
        remove: remove,
        clear: clear,
        refreshBadge: refreshBadge,
        toast: toast
    };
})();
