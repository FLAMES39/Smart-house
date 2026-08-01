window.isSelectorFromPoint = function (left, top, selector) {
    const element = document.elementFromPoint(left, top);
    return element && element.closest(selector) !== null;
};

window.smartHouseLayout = window.smartHouseLayout || {};

window.smartHouseLayout.toggleFullscreen = function () {
    const element = document.documentElement;
    if (!document.fullscreenElement) {
        if (element.requestFullscreen) {
            element.requestFullscreen();
        }
    } else {
        if (document.exitFullscreen) {
            document.exitFullscreen();
        }
    }
};

window.triggerResizeEvent = function () {
    window.dispatchEvent(new Event('resize'));
};

window.getImageEditorCanvas = function () {
    const canvases = document.querySelectorAll("canvas");
    let best = null;
    let bestArea = 0;

    canvases.forEach(function (c) {
        const area = c.width * c.height;
        if (area > bestArea) {
            bestArea = area;
            best = c;
        }
    });

    if (!best) {
        console.warn("[ImageEditor] No canvas found");
        return null;
    }

    console.log("[ImageEditor] Canvas found:", best.width, "x", best.height);

    try {
        const copy = document.createElement("canvas");
        copy.width = best.width;
        copy.height = best.height;
        const ctx = copy.getContext("2d");
        ctx.drawImage(best, 0, 0);
        const result = copy.toDataURL("image/png");
        console.log("[ImageEditor] Success, data length:", result.length);
        return result;
    } catch (e) {
        console.error("[ImageEditor] Canvas copy failed:", e);
        return null;
    }
};
window.smartHouseTheme = window.smartHouseTheme || {};

window.smartHouseTheme.getCssVariable = function (selector, variableName) {
    const element = document.querySelector(selector) || document.documentElement;
    const value = getComputedStyle(element).getPropertyValue(variableName);

    return value ? value.trim() : "";
};