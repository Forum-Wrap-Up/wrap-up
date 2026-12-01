(() => {
    const button = document.querySelector("[data-copy-code]");
    const code = document.querySelector("#verification-code");
    const status = document.querySelector("[data-copy-status]");
    if (!button || !code || !status || !navigator.clipboard)
        return;

    button.hidden = false;
    button.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(code.value);
            status.textContent = "Codice copiato.";
        } catch {
            code.focus();
            code.select();
            status.textContent = "Seleziona e copia il codice manualmente.";
        }
    });
})();
