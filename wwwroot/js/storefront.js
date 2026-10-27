/* Storefront: three-bar search (medicine / pharmacy / location) and cart entry for visitors. */
(function () {
    "use strict";

    const form = document.getElementById("storefrontSearchForm");

    if (form) {
        form.addEventListener("submit", function () {
            ["search", "pharmacy", "location"].forEach(function (name) {
                const field = form.querySelector('[name="' + name + '"]');
                if (field) field.value = field.value.trim();
            });
        });
    }

    // Signed-out visitors are sent to login before anything lands in a cart.
    document.addEventListener("click", function (event) {
        const button = event.target.closest(".mg-add-to-cart");
        if (!button || window.MediGuardCart) return;

        event.preventDefault();
        const target = button.closest(".card");
        if (target) target.classList.add("shadow");

        const message = "Please sign in to keep items in your cart.";
        let note = document.getElementById("storefrontSignInNote");
        if (!note) {
            note = document.createElement("div");
            note.id = "storefrontSignInNote";
            note.className = "alert alert-warning position-fixed bottom-0 end-0 m-3 shadow";
            note.style.zIndex = "1091";
            note.innerHTML = '<i class="bi bi-person-lock me-1"></i>' + message +
                ' <a class="fw-semibold ms-1" id="storefrontSignInLink" href="/Account/Login">Sign in</a>';
            document.body.appendChild(note);
            setTimeout(function () { note.remove(); }, 6000);
        }

        const link = document.getElementById("storefrontSignInLink");
        if (link) link.href = "/Account/Login?returnUrl=" + encodeURIComponent(window.location.pathname + window.location.search);
    }, true);
})();
