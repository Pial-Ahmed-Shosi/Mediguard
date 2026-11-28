(function () {
    const barcodeInput = document.getElementById('barcodeInput');
    if (!barcodeInput) return;

    const feedback = document.getElementById('barcodeFeedback');
    const excludeId = barcodeInput.dataset.excludeId || '';
    let timer = null;

    function setState(cls, html) {
        feedback.className = 'form-text ' + cls;
        feedback.innerHTML = html;
    }

    barcodeInput.addEventListener('input', function () {
        clearTimeout(timer);
        const barcode = barcodeInput.value.trim();
        if (!barcode) {
            setState('text-muted', 'Barcode is required and must be unique inside your pharmacy.');
            return;
        }

        setState('text-muted', '<span class="spinner-border spinner-border-sm me-1"></span>Checking barcode…');
        timer = setTimeout(function () {
            fetch('/Medicine/CheckBarcode?barcode=' + encodeURIComponent(barcode) + '&excludeId=' + encodeURIComponent(excludeId))
                .then(function (r) { return r.json(); })
                .then(function (data) {
                    if (data.isUnique) {
                        setState('text-success', '<i class="bi bi-check-circle me-1"></i>Barcode is available.');
                    } else {
                        setState('text-danger', '<i class="bi bi-exclamation-triangle me-1"></i>This barcode is already used by another medicine.');
                    }
                })
                .catch(function () {
                    setState('text-muted', 'Could not verify the barcode right now.');
                });
        }, 350);
    });
})();
