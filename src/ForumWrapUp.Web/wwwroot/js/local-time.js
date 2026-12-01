(() => {
    const formatter = new Intl.DateTimeFormat(document.documentElement.lang || undefined, {
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit"
    });

    document.querySelectorAll("time[data-local-time]").forEach((time) => {
        const date = new Date(time.dateTime);
        if (Number.isNaN(date.getTime()))
            return;

        time.textContent = formatter.format(date);
        time.hidden = false;
        const container = time.closest("[data-local-time-container]");
        if (container)
            container.hidden = false;
    });
})();
