document.addEventListener("DOMContentLoaded", function () {
    const form = document.getElementById("pharmacyRegisterForm");
    if (!form) return;

    const domainInput = document.getElementById("PharmacyDomain");
    const emailInput = document.getElementById("ManagerEmail");
    const passwordInput = document.getElementById("Password");
    const domainError = document.getElementById("domainError");
    const passwordError = document.getElementById("passwordError");

    form.addEventListener("submit", function (event) {
        domainError.style.display = "none";
        passwordError.style.display = "none";

        const pharmacyDomain = domainInput.value.trim().replace(/^@/, "").toLowerCase();
        const emailDomain = emailInput.value.trim().split("@")[1]?.toLowerCase();
        const domainMatches = pharmacyDomain.length > 0 && emailDomain === pharmacyDomain;
        const strongPassword = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^\da-zA-Z]).{8,}$/.test(passwordInput.value);

        if (!domainMatches) {
            domainError.textContent = "Manager email domain must match the pharmacy domain.";
            domainError.style.display = "block";
        }

        if (!strongPassword) {
            passwordError.textContent = "Password must be at least 8 characters and include a symbol, number, uppercase and lowercase letter.";
            passwordError.style.display = "block";
        }

        if (!domainMatches || !strongPassword) {
            event.preventDefault();
        }
    });
});
