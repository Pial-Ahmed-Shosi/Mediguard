(() => {
    "use strict";

    const table = document.getElementById("userTableContainer");
    const searchInput = document.getElementById("userSearchInput");
    const tabs = document.querySelectorAll("#roleFilterTabs .nav-link");
    const prevBtn = document.getElementById("userPrevPage");
    const nextBtn = document.getElementById("userNextPage");
    const pageLabel = document.getElementById("userPageLabel");
    const pagination = document.getElementById("userPagination");
    const csrf = window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || "";

    const modal = document.getElementById("roleAssignmentModal");
    const staffForm = document.getElementById("addStaffForm");

    const state = { role: "All", status: "All", page: 1, userId: null };
    let debounce;

    const permissionInputs = () => Array.from(
        document.querySelectorAll("#roleAssignmentForm .perm-checkbox, #perm_b2b_mediplus"));

    // ---------- feedback ----------
    function toast(type, message) {
        const host = document.getElementById("mg-toast-host") || (() => {
            const div = document.createElement("div");
            div.id = "mg-toast-host";
            div.className = "position-fixed top-0 end-0 p-3";
            div.style.zIndex = "1080";
            document.body.appendChild(div);
            return div;
        })();

        const alert = document.createElement("div");
        alert.className = `alert alert-${type === "success" ? "success" : "danger"} alert-dismissible fade show shadow-sm`;
        alert.setAttribute("role", "alert");
        alert.textContent = message;

        const close = document.createElement("button");
        close.type = "button";
        close.className = "btn-close";
        close.dataset.bsDismiss = "alert";
        close.setAttribute("aria-label", "Close");

        alert.appendChild(close);
        host.appendChild(alert);
        setTimeout(() => alert.remove(), 4000);
    }

    // ---------- list ----------
    async function refresh() {
        if (!table) return;
        const params = new URLSearchParams({
            searchTerm: searchInput ? searchInput.value.trim() : "",
            role: state.role,
            status: state.status,
            page: String(state.page)
        });

        table.style.opacity = "0.5";
        try {
            const response = await fetch(`/User/GetFilteredUsers?${params}`, {
                headers: { "X-Requested-With": "XMLHttpRequest" },
                credentials: "same-origin"
            });
            if (!response.ok) throw new Error(`Status ${response.status}`);
            table.innerHTML = await response.text();
            updatePagination();
        } catch (err) {
            console.error(err);
            toast("error", "Failed to load the staff list.");
        } finally {
            table.style.opacity = "1";
        }
    }

    function updatePagination() {
        if (!pagination) return;
        pagination.classList.toggle("d-none", state.page <= 1);
        if (pageLabel) pageLabel.textContent = `Page ${state.page}`;
        if (prevBtn) prevBtn.disabled = state.page <= 1;
    }

    if (searchInput) {
        searchInput.addEventListener("input", () => {
            clearTimeout(debounce);
            debounce = setTimeout(() => { state.page = 1; refresh(); }, 300);
        });
    }

    tabs.forEach(tab => tab.addEventListener("click", (event) => {
        event.preventDefault();
        tabs.forEach(t => t.classList.remove("active"));
        tab.classList.add("active");

        state.role = tab.dataset.role ?? "All";
        state.status = tab.dataset.status ?? "All";
        if (tab.dataset.role) state.status = "All";
        if (tab.dataset.status) state.role = "All";
        state.page = 1;
        refresh();
    }));

    if (prevBtn) prevBtn.addEventListener("click", () => { if (state.page > 1) { state.page--; refresh(); } });
    if (nextBtn) nextBtn.addEventListener("click", () => { state.page++; refresh(); });

    // ---------- add staff ----------
    if (staffForm) {
        staffForm.addEventListener("submit", async (event) => {
            event.preventDefault();
            const button = document.getElementById("btnSaveStaff");
            const feedback = document.getElementById("staffFormFeedback");
            const tempBox = document.getElementById("staffTempPassword");

            const payload = {
                fullName: document.getElementById("staffFullName").value.trim(),
                email: document.getElementById("staffEmail").value.trim(),
                role: document.getElementById("staffRole").value,
                phone: document.getElementById("staffPhone").value.trim() || null
            };

            if (!payload.fullName || !payload.email) {
                showFeedback(feedback, "danger", "Full name and email are required.");
                return;
            }

            button.disabled = true;
            try {
                const response = await fetch("/User/CreateStaff", {
                    method: "POST",
                    headers: { "Content-Type": "application/json", "RequestVerificationToken": csrf },
                    credentials: "same-origin",
                    body: JSON.stringify(payload)
                });
                const data = await response.json().catch(() => ({}));

                if (!response.ok || data.success !== true) throw new Error(data.message || "Could not create the account.");

                showFeedback(feedback, "success", data.message || "Staff account created.");
                if (data.tempPassword && tempBox) {
                    document.getElementById("staffTempPasswordValue").textContent = data.tempPassword;
                    tempBox.classList.remove("d-none");
                }
                staffForm.reset();
                refresh();
            } catch (err) {
                showFeedback(feedback, "danger", err.message);
            } finally {
                button.disabled = false;
            }
        });
    }

    function showFeedback(node, tone, message) {
        if (!node) return;
        node.className = `alert alert-${tone} py-2 small`;
        node.textContent = message;
    }

    // ---------- permission modal ----------
    document.addEventListener("click", (event) => {
        const trigger = event.target.closest(".assign-role-btn");
        if (!trigger) return;

        event.preventDefault();
        const userId = trigger.dataset.id;
        if (!userId) {
            toast("error", "Invalid staff user selected.");
            return;
        }

        state.userId = userId;
        setModalIdentity(trigger.dataset.name, trigger.dataset.role);
        bootstrap.Modal.getOrCreateInstance(modal).show();
        loadPermissions(userId);
    });

    function setModalIdentity(name, role) {
        const nameLabel = document.getElementById("modalUserName");
        const roleLabel = document.getElementById("modalUserRole");
        const avatar = document.getElementById("modalUserAvatar");
        const hidden = document.getElementById("modalUserId");

        if (hidden) hidden.value = state.userId;
        if (nameLabel) nameLabel.textContent = name || "Staff member";
        if (roleLabel) roleLabel.textContent = role || "Staff Member";
        if (avatar) {
            const initials = (name || "")
                .split(" ")
                .filter(Boolean)
                .map(part => part[0])
                .join("")
                .toUpperCase()
                .slice(0, 2);
            avatar.textContent = initials || "MG";
        }
    }

    async function loadPermissions(userId) {
        const form = document.getElementById("roleAssignmentForm");
        const loader = document.getElementById("permissionModalLoader");
        const save = document.getElementById("btnSavePermissions");

        form?.classList.add("d-none");
        loader?.classList.remove("d-none");
        if (save) save.disabled = true;

        try {
            const response = await fetch(`/User/Permissions/${encodeURIComponent(userId)}`, {
                headers: { "X-Requested-With": "XMLHttpRequest" },
                credentials: "same-origin"
            });
            const payload = await response.json().catch(() => ({}));
            if (!response.ok || payload.success === false) throw new Error(payload.message || "Could not load permissions.");

            applyPermissions(payload.data || {});
        } catch (err) {
            console.error(err);
            toast("error", err.message);
        } finally {
            loader?.classList.add("d-none");
            form?.classList.remove("d-none");
            if (save) save.disabled = false;
        }
    }

    function applyPermissions(data) {
        const granted = new Set((data.permissions || []).map(code => code.toLowerCase()));
        const mediPlusActive = data.isMediPlusActive === true;

        permissionInputs().forEach(input => {
            input.checked = granted.has(input.value.toLowerCase());
        });

        const mediSwitch = document.getElementById("perm_b2b_mediplus");
        const mediCard = document.getElementById("mediPlusCard");
        const wrapper = document.getElementById("mediPlusSwitchWrapper");

        if (mediSwitch) {
            mediSwitch.disabled = !mediPlusActive && !mediSwitch.checked;
            if (!mediPlusActive) mediSwitch.checked = false;
        }
        if (mediCard) mediCard.style.opacity = mediPlusActive ? "1" : "0.65";

        if (wrapper) {
            if (mediPlusActive) {
                bootstrap.Tooltip.getInstance(wrapper)?.dispose();
                wrapper.removeAttribute("title");
            } else {
                wrapper.setAttribute("title", "Requires Active Medi+ Subscription");
                new bootstrap.Tooltip(wrapper);
            }
        }
    }

    const saveBtn = document.getElementById("btnSavePermissions");
    saveBtn?.addEventListener("click", async () => {
        if (!state.userId) {
            toast("error", "Missing user ID.");
            return;
        }

        const granted = [];
        const revoked = [];

        permissionInputs().forEach(input => {
            if (input.disabled) return;
            (input.checked ? granted : revoked).push(input.value);
        });

        saveBtn.disabled = true;
        const spinner = document.getElementById("saveBtnSpinner");
        spinner?.classList.remove("d-none");

        try {
            const response = await fetch("/User/UpdatePermissions", {
                method: "POST",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": csrf },
                credentials: "same-origin",
                body: JSON.stringify({ userId: state.userId, permissions: granted, revokedPermissions: revoked })
            });
            const data = await response.json().catch(() => ({}));
            if (!response.ok || data.success !== true) throw new Error(data.message || "Could not save permissions.");

            toast("success", data.message || "Permissions updated.");
            bootstrap.Modal.getInstance(modal)?.hide();
            refresh();
        } catch (err) {
            console.error(err);
            toast("error", err.message);
        } finally {
            spinner?.classList.add("d-none");
            saveBtn.disabled = false;
        }
    });

    window.refreshUserList = refresh;
})();
