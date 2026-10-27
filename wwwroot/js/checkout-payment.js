(function () {
    'use strict';

    var form = document.getElementById('checkout-form');
    if (!form) {
        return;
    }

    var addressField = document.getElementById('addressField');
    var addressInput = document.getElementById('address');
    var pickupNote = document.getElementById('pickupNote');
    var noteCod = document.getElementById('noteCod');
    var savedWallets = document.getElementById('savedWallets');
    var savedCards = document.getElementById('savedCards');
    var instrumentPanel = document.getElementById('instrumentPanel');
    var walletField = document.getElementById('walletField');
    var cardField = document.getElementById('cardField');
    var walletLabel = document.querySelector('label[for="walletAccount"]');
    var button = document.getElementById('placeOrderButton');
    var buttonLabel = document.getElementById('placeOrderLabel');
    var total = document.getElementById('orderTotal').value;
    var symbol = '৳';

    function currency(amount) {
        return symbol + ' ' + Number(amount).toLocaleString('en-US', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    }

    function methodInput() {
        return form.querySelector('input[name="Method"]:checked');
    }

    function savedInput() {
        return form.querySelector('input[name="SavedMethodId"]:checked');
    }

    function pickStyle() {
        form.querySelectorAll('.pick').forEach(function (label) {
            var input = label.querySelector('input');
            if (input) {
                label.classList.toggle('checked', input.checked);
            }
        });
    }

    function usingSaved() {
        var saved = savedInput();
        if (!saved) {
            return false;
        }

        var method = methodInput();
        if (!method) {
            return false;
        }

        if (saved.dataset.savedPm !== method.dataset.pm) {
            return false;
        }

        return !saved.dataset.savedProvider || saved.dataset.savedProvider === method.dataset.provider;
    }

    function refresh() {
        var method = methodInput();
        var kind = method ? method.dataset.pm : 'COD';
        var provider = method ? method.dataset.provider : '';

        if (noteCod) {
            noteCod.hidden = kind !== 'COD';
        }

        if (savedWallets) {
            savedWallets.hidden = kind !== 'WALLET';
            savedWallets.querySelectorAll('.saved-block').forEach(function (block) {
                block.hidden = block.dataset.savedFor !== provider;
            });
        }

        if (savedCards) {
            savedCards.hidden = kind !== 'CARD';
        }

        var needsInstrument = kind !== 'COD' && !usingSaved();
        if (instrumentPanel) {
            instrumentPanel.hidden = !needsInstrument;
        }

        if (walletField) {
            walletField.hidden = kind !== 'WALLET';
        }

        if (cardField) {
            cardField.hidden = kind !== 'CARD';
        }

        if (walletLabel) {
            walletLabel.textContent = (provider === 'BKASH' ? 'bKash' : provider === 'NAGAD' ? 'Nagad' : provider === 'ROCKET' ? 'Rocket' : 'Wallet') + ' NUMBER';
        }

        if (buttonLabel) {
            var chosen = savedInput();
            if (kind === 'COD') {
                buttonLabel.textContent = 'Place order';
            } else if (needsInstrument) {
                buttonLabel.textContent = 'Pay ' + currency(total);
            } else {
                buttonLabel.textContent = 'Pay ' + currency(total) + ' with ' + (chosen ? chosen.closest('.pick').querySelector('.pick-title').textContent.trim() : 'saved method');
            }
        }

        var fulfillment = form.querySelector('input[name="Fulfillment"]:checked');
        var isDelivery = !fulfillment || fulfillment.value === 'delivery';

        if (addressField) {
            addressField.hidden = !isDelivery;
        }

        if (addressInput) {
            addressInput.disabled = !isDelivery;
        }

        if (pickupNote) {
            pickupNote.hidden = isDelivery;
        }

        pickStyle();
    }

    form.addEventListener('change', function (event) {
        if (!event.target.matches('input[name="Method"], input[name="SavedMethodId"], input[name="Fulfillment"]')) {
            return;
        }

        if (event.target.matches('input[name="SavedMethodId"]')) {
            var provider = event.target.dataset.savedProvider || 'CARD';
            var match = form.querySelector('input[name="Method"][value="' + provider + '"]');
            if (match) {
                match.checked = true;
            }
        }

        refresh();
    });

    form.addEventListener('submit', function (event) {
        var method = methodInput();
        var kind = method ? method.dataset.pm : 'COD';
        var fulfillment = form.querySelector('input[name="Fulfillment"]:checked');
        var isDelivery = !fulfillment || fulfillment.value === 'delivery';
        var phone = document.getElementById('phone');
        var error = null;

        if (isDelivery) {
            var address = document.getElementById('address');
            if (!address.value.trim() || address.value.trim().length < 8) {
                address.focus();
                error = 'Please type your full delivery address.';
            } else if (!digitsOf(phone.value).length) {
                phone.focus();
                error = 'Please give the rider a contact number.';
            }
        }

        if (!error && kind !== 'COD' && !usingSaved()) {
            if (kind === 'WALLET') {
                var wallet = document.getElementById('walletAccount');
                if (digitsOf(wallet.value).length < 11) {
                    wallet.focus();
                    error = 'Enter the wallet number you want to pay from (01XXXXXXXXX).';
                }
            } else if (kind === 'CARD') {
                var card = document.getElementById('cardNumber');
                if (digitsOf(card.value).length < 15) {
                    card.focus();
                    error = 'Enter a valid card number, or choose a saved card.';
                }
            }
        }

        if (error) {
            event.preventDefault();
            showCheckoutError(error);
            return;
        }

        if (button) {
            button.disabled = true;
            if (buttonLabel) {
                buttonLabel.textContent = 'Confirming...';
            }
            window.setTimeout(function () {
                button.disabled = false;
                refresh();
            }, 15000);
        }
    });

    function digitsOf(value) {
        return (value || '').replace(/\D/g, '');
    }

    function showCheckoutError(message) {
        var existing = document.getElementById('checkoutError');
        if (existing) {
            existing.querySelector('div').textContent = message;
            existing.scrollIntoView({ behavior: 'smooth', block: 'center' });
            return;
        }

        var alert = document.createElement('div');
        alert.id = 'checkoutError';
        alert.className = 'alert alert-warning d-flex gap-2 align-items-start';
        alert.innerHTML = '<i class="bi bi-exclamation-triangle-fill mt-1"></i><div></div>';
        alert.querySelector('div').textContent = message;

        var heading = form.previousElementSibling;
        form.parentNode.insertBefore(alert, heading);
        alert.scrollIntoView({ behavior: 'smooth', block: 'center' });
    }

    document.querySelectorAll('.delete-saved').forEach(function (trigger) {
        trigger.addEventListener('click', function (event) {
            event.preventDefault();
            event.stopPropagation();

            var id = trigger.dataset.methodId;
            if (!id || !window.confirm('Remove this saved payment method?')) {
                return;
            }

            var forgetForm = document.getElementById('forgetMethodForm');
            if (forgetForm) {
                document.getElementById('forgetMethodId').value = id;
                forgetForm.submit();
            }
        });
    });

    refresh();
})();
