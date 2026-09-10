(() => {
    const mode = document.querySelector("#delivery-mode");
    const external = document.querySelector("#external-url-field");
    const hosted = document.querySelector("#hosted-template-field");
    if (!mode || !external || !hosted) return;
    const update = () => {
        const isHosted = mode.value === "Hosted";
        external.hidden = isHosted;
        hosted.hidden = !isHosted;
    };
    mode.addEventListener("change", update);
    update();
})();
