(() => {
    "use strict";
    document.querySelector("#complete-task")?.addEventListener("click", () => {
        document.querySelector("#result").hidden = false;
        history.pushState({}, "", `${location.pathname.replace(/\/$/, "")}/completed`);
    });
})();
