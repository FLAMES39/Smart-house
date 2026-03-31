window.isSelectorFromPoint = function (left, top, selector) {
    const element = document.elementFromPoint(left, top);
    return element && element.closest(selector) !== null;
};
