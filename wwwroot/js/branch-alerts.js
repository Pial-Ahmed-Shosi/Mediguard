document.addEventListener("DOMContentLoaded", function () {
    const selectAll = document.getElementById("selectAllAlerts");
    const btnAcknowledge = document.getElementById("btnAcknowledge");
    const feedback = document.getElementById("acknowledgeFeedback");

    if (!selectAll || !btnAcknowledge) {
        return;
    }

    function boxes() {
        return Array.from(document.querySelectorAll(".alert-checkbox"));
    }

    function refreshButton() {
        const checked = boxes().filter(cb => cb.checked);
        btnAcknowledge.disabled = checked.length === 0;
        btnAcknowledge.innerHTML = '<i class="bi bi-check2 me-1"></i>Acknowledge selected'
            + (checked.length > 0 ? ` (${checked.length})` : "");
    }

    selectAll.addEventListener("change", function () {
        boxes().forEach(cb => { cb.checked = selectAll.checked; });
        refreshButton();
    });

    boxes().forEach(cb => cb.addEventListener("change", function () {
        selectAll.checked = boxes().every(box => box.checked);
        refreshButton();
    }));

    btnAcknowledge.addEventListener("click", function () {
        const checked = boxes().filter(cb => cb.checked);
        const ids = checked.map(cb => parseInt(cb.value, 10));

        btnAcknowledge.disabled = true;
        feedback.textContent = "Saving…";
        feedback.className = "small text-muted";

        fetch("/Notification/AcknowledgeAlerts", {
            method: "POST",
            headers: {
                "Content-Type": "application/json",
                "RequestVerificationToken": window.MEDIGUARD_REQUEST_VERIFICATION_TOKEN || ""
            },
            body: JSON.stringify({ ids: ids })
        })
            .then(response => response.json().then(body => ({ ok: response.ok, body: body })))
            .then(result => {
                if (!result.ok || !result.body.success) {
                    feedback.textContent = (result.body && result.body.message) || "Could not acknowledge these alerts.";
                    feedback.className = "small text-danger";
                    refreshButton();
                    return;
                }

                checked.forEach(cb => {
                    const card = document.getElementById(`alert-${cb.value}`);
                    if (card) {
                        card.remove();
                    }
                });

                selectAll.checked = false;
                feedback.textContent = result.body.message || "Alerts acknowledged.";
                feedback.className = "small text-success";

                if (document.querySelectorAll(".alert-checkbox").length === 0) {
                    window.location.reload();
                }
            })
            .catch(() => {
                feedback.textContent = "Could not reach the server. Try again.";
                feedback.className = "small text-danger";
                refreshButton();
            });
    });

    refreshButton();
});
