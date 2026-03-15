(function () {
    var PAGINATION_SELECTOR = '[id$="PageBtns"], #paginationControls, #siPageBtns, #stktPageBtns, #custPageBtns, #soPageBtns';
    window.beBuildCompactPagination = function (currentPage, totalPages, goPageFnName) {
        var safeTotal = Math.max(1, totalPages || 1);
        var safeCurrent = Math.min(Math.max(1, currentPage || 1), safeTotal);
        var pages = [1, safeTotal, safeCurrent - 1, safeCurrent, safeCurrent + 1]
            .filter(function (p) { return p >= 1 && p <= safeTotal; })
            .filter(function (p, i, arr) { return arr.indexOf(p) === i; })
            .sort(function (a, b) { return a - b; });

        var html = '';
        html += '<button onclick="' + goPageFnName + '(' + (safeCurrent - 1) + ')" class="be-page-btn is-nav" ' + (safeCurrent === 1 ? 'disabled' : '') + '>Previous</button>';
        var last = 0;
        pages.forEach(function (p) {
            if (last && p - last > 1) {
                html += '<span class="be-page-ellipsis">...</span>';
            }
            html += '<button onclick="' + goPageFnName + '(' + p + ')" class="be-page-btn' + (p === safeCurrent ? ' is-current' : '') + '">' + p + '</button>';
            last = p;
        });
        html += '<button onclick="' + goPageFnName + '(' + (safeCurrent + 1) + ')" class="be-page-btn is-nav is-next" ' + (safeCurrent === safeTotal ? 'disabled' : '') + '>Next</button>';
        return html;
    };

    function normalizeLabel(el) {
        var text = (el.textContent || "").trim().toLowerCase();
        var title = ((el.getAttribute("title") || "") + " " + (el.getAttribute("aria-label") || "")).trim().toLowerCase();
        var combined = (title + " " + text).trim();
        if (combined.indexOf("view") !== -1 || combined.indexOf("details") !== -1) return "view";
        if (combined.indexOf("edit") !== -1 || combined.indexOf("update") !== -1) return "edit";
        if (combined.indexOf("deactivate") !== -1 || combined.indexOf("activate") !== -1) return "toggle";
        if (
            combined.indexOf("archive") !== -1 ||
            combined.indexOf("delete") !== -1 ||
            combined.indexOf("remove") !== -1
        ) {
            return "archive";
        }
        return "";
    }

    function getIconMarkup(type) {
        if (type === "edit") {
            return '<svg fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M11 5H6a2 2 0 00-2 2v11a2 2 0 002 2h11a2 2 0 002-2v-5M16.5 3.5a2.121 2.121 0 113 3L12 14l-4 1 1-4 7.5-7.5z"></path></svg>';
        }
        if (type === "toggle") {
            return '<svg fill="none" stroke="currentColor" viewBox="0 0 24 24"><rect x="2.5" y="7" width="19" height="10" rx="5" ry="5" stroke-width="2"></rect><circle cx="16.5" cy="12" r="3.2" fill="currentColor" stroke="none"></circle><path d="M15.2 12l0.9 0.9 2-2" stroke="#ffffff" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"></path></svg>';
        }
        if (type === "archive") {
            return '<svg fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M5 8l1-3h12l1 3M4 8h16v10a2 2 0 01-2 2H6a2 2 0 01-2-2V8zm6 4h4"></path></svg>';
        }
        return '<svg fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M15 12a3 3 0 11-6 0 3 3 0 016 0z"></path><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M2.458 12C3.732 7.943 7.523 5 12 5s8.268 2.943 9.542 7c-1.274 4.057-5.065 7-9.542 7s-8.268-2.943-9.542-7z"></path></svg>';
    }

    function shouldSkip(el) {
        if (!el || el.dataset.beActionNormalized === "1") return true;
        if (!el.closest("table")) return true;
        if (el.closest("nav")) return true;
        if (el.closest("#notifDropdown") || el.closest("#cuNotifDropdown")) return true;
        var text = (el.textContent || "").toLowerCase();
        if (text.indexOf("restore") !== -1) return true;
        return false;
    }

    function normalizeActionElement(el) {
        if (shouldSkip(el)) return;
        var type = normalizeLabel(el);
        if (!type) return;

        el.classList.add("be-action-btn");
        if (type === "view") el.classList.add("be-action-view");
        if (type === "edit") el.classList.add("be-action-edit");
        if (type === "archive") el.classList.add("be-action-archive");
        if (type === "toggle") el.classList.add("be-action-toggle");

        var label = (el.textContent || "").trim();

        if (type === "view") {
            el.setAttribute("title", "View");
            el.setAttribute("aria-label", "View");
            el.innerHTML = getIconMarkup("view");
        } else if (type === "edit") {
            el.setAttribute("title", "Edit");
            el.setAttribute("aria-label", "Edit");
            el.innerHTML = getIconMarkup("edit");
        } else if (type === "toggle") {
            var toggleLabel = label || "Toggle";
            el.setAttribute("title", toggleLabel);
            el.setAttribute("aria-label", toggleLabel);
            el.innerHTML = getIconMarkup("toggle");
        } else {
            el.innerHTML = getIconMarkup("archive");
            el.setAttribute("aria-label", "Archive");
            el.setAttribute("title", "Archive");
        }

        el.dataset.beActionNormalized = "1";
    }

    function applyGlobalActionButtonStyle(root) {
        var scope = root || document;
        var actions = scope.querySelectorAll("table a, table button");
        actions.forEach(normalizeActionElement);
    }

    document.addEventListener("DOMContentLoaded", function () {
        applyGlobalActionButtonStyle(document);

        var observer = new MutationObserver(function (mutations) {
            mutations.forEach(function (mutation) {
                mutation.addedNodes.forEach(function (node) {
                    if (node.nodeType !== 1) return;
                    if (node.matches && (node.matches("a") || node.matches("button"))) {
                        normalizeActionElement(node);
                    }
                    if (node.querySelectorAll) {
                        applyGlobalActionButtonStyle(node);
                    }
                });
            });
        });

        observer.observe(document.body, { childList: true, subtree: true });
    });
})();

(function () {
    function canEnhanceSearchInput(input) {
        if (!input || input.dataset.beSearchEnhanced === "1") return false;
        if (input.disabled || input.readOnly) return false;

        var type = (input.getAttribute("type") || "text").toLowerCase();
        if (type !== "text" && type !== "search") return false;

        var id = (input.id || "").toLowerCase();
        var name = (input.name || "").toLowerCase();
        var cls = (input.className || "").toLowerCase();
        var placeholder = (input.getAttribute("placeholder") || "").toLowerCase();
        var searchable = type === "search"
            || id.indexOf("search") !== -1
            || name.indexOf("search") !== -1
            || cls.indexOf("search") !== -1
            || placeholder.indexOf("search") !== -1;

        return searchable;
    }

    function toggleResetButton(input, btn) {
        if (!input || !btn) return;
        var hasValue = (input.value || "").trim().length > 0;
        btn.classList.toggle("is-visible", hasValue);
    }

    function enhanceSearchInput(input) {
        if (!canEnhanceSearchInput(input)) return;
        var parent = input.parentElement;
        if (!parent) return;

        parent.classList.add("be-search-reset-wrap");
        input.classList.add("be-search-reset-enabled");

        var btn = parent.querySelector(".be-search-reset-btn");
        if (!btn) {
            btn = document.createElement("button");
            btn.type = "button";
            btn.className = "be-search-reset-btn";
            btn.setAttribute("aria-label", "Clear search");
            btn.setAttribute("title", "Clear search");
            btn.innerHTML = '<svg viewBox="0 0 24 24" width="12" height="12" fill="none" stroke="currentColor" stroke-width="2"><path stroke-linecap="round" stroke-linejoin="round" d="M18 6L6 18M6 6l12 12"></path></svg>';
            parent.appendChild(btn);
        }

        var syncState = function () {
            toggleResetButton(input, btn);
        };

        input.addEventListener("input", syncState);
        input.addEventListener("change", syncState);
        btn.addEventListener("click", function () {
            input.value = "";
            input.focus();
            input.dispatchEvent(new Event("input", { bubbles: true }));
            input.dispatchEvent(new Event("change", { bubbles: true }));
            syncState();
        });

        input.dataset.beSearchEnhanced = "1";
        syncState();
    }

    function applySearchReset(root) {
        var scope = root || document;
        if (scope.matches && scope.matches("input")) {
            enhanceSearchInput(scope);
        }
        var inputs = scope.querySelectorAll
            ? scope.querySelectorAll('input[type="text"], input[type="search"], input:not([type])')
            : [];
        inputs.forEach(enhanceSearchInput);
    }

    document.addEventListener("DOMContentLoaded", function () {
        applySearchReset(document);

        var observer = new MutationObserver(function (mutations) {
            mutations.forEach(function (mutation) {
                mutation.addedNodes.forEach(function (node) {
                    if (node.nodeType !== 1) return;
                    applySearchReset(node);
                });
            });
        });
        observer.observe(document.body, { childList: true, subtree: true });
    });
})();

(function () {
    function isNumericButton(btn) {
        if (!btn) return false;
        var text = (btn.textContent || "").trim();
        return /^\d+$/.test(text);
    }

    function getCurrentPageNumber(buttons) {
        var current = 1;
        buttons.forEach(function (btn) {
            var text = (btn.textContent || "").trim();
            if (!/^\d+$/.test(text)) return;
            var looksCurrent = btn.classList.contains("bg-blue-600")
                || btn.classList.contains("text-white")
                || btn.classList.contains("be-tab-active")
                || btn.classList.contains("is-current");
            if (looksCurrent) current = parseInt(text, 10);
        });
        return current;
    }

    function getPageCount(buttons) {
        var maxPage = 1;
        buttons.forEach(function (btn) {
            var text = (btn.textContent || "").trim();
            if (/^\d+$/.test(text)) {
                maxPage = Math.max(maxPage, parseInt(text, 10));
            }
        });
        return maxPage;
    }

    function styleButton(btn, currentPage) {
        var label = (btn.textContent || "").trim();
        var lower = label.toLowerCase();
        btn.classList.add("be-page-btn");
        btn.classList.remove("bg-blue-600", "text-white");
        btn.classList.remove("is-nav", "is-next", "is-current");

        if (lower === "previous" || lower === "prev") {
            btn.classList.add("is-nav");
        } else if (lower === "next") {
            btn.classList.add("is-nav", "is-next");
        } else if (/^\d+$/.test(label) && parseInt(label, 10) === currentPage) {
            btn.classList.add("is-current");
        }
    }

    function mountEllipsis(container, prevBtn, nextBtn, numericButtons, currentPage, totalPages) {
        if (totalPages <= 7) return;

        var allowed = new Set([1, totalPages, currentPage - 1, currentPage, currentPage + 1]);
        var survivors = numericButtons.filter(function (btn) {
            var n = parseInt((btn.textContent || "").trim(), 10);
            return allowed.has(n);
        });

        container.innerHTML = "";
        if (prevBtn) container.appendChild(prevBtn);

        var lastShown = 0;
        survivors.forEach(function (btn) {
            var n = parseInt((btn.textContent || "").trim(), 10);
            if (lastShown && n - lastShown > 1) {
                var dots = document.createElement("span");
                dots.className = "be-page-ellipsis";
                dots.textContent = "...";
                container.appendChild(dots);
            }
            container.appendChild(btn);
            lastShown = n;
        });

        if (nextBtn) container.appendChild(nextBtn);
    }

    function stylePaginationContainer(container) {
        if (!container) return;
        container.classList.add("be-pagination-shell");

        var allButtons = Array.from(container.querySelectorAll("button"));
        if (!allButtons.length) return;

        var prevBtn = allButtons.find(function (btn) {
            var t = (btn.textContent || "").trim().toLowerCase();
            return t === "previous" || t === "prev";
        }) || null;
        var nextBtn = allButtons.find(function (btn) {
            var t = (btn.textContent || "").trim().toLowerCase();
            return t === "next";
        }) || null;

        var numericButtons = allButtons.filter(isNumericButton);
        var currentPage = getCurrentPageNumber(allButtons);
        var totalPages = getPageCount(allButtons);

        mountEllipsis(container, prevBtn, nextBtn, numericButtons, currentPage, totalPages);

        Array.from(container.querySelectorAll("button")).forEach(function (btn) {
            styleButton(btn, currentPage);
        });
    }

    function applyPaginationTheme(root) {
        var scope = root || document;
        if (scope.matches && scope.matches(PAGINATION_SELECTOR)) {
            stylePaginationContainer(scope);
        }
        var fixedTargets = scope.querySelectorAll(PAGINATION_SELECTOR);
        fixedTargets.forEach(stylePaginationContainer);
    }

    document.addEventListener("DOMContentLoaded", function () {
        applyPaginationTheme(document);
        window.beApplyPaginationTheme = function (root) {
            applyPaginationTheme(root || document);
        };

        document.addEventListener("click", function (event) {
            var btn = event.target && event.target.closest ? event.target.closest("button") : null;
            if (!btn) return;
            var container = btn.closest(PAGINATION_SELECTOR);
            if (!container) return;
            setTimeout(function () {
                stylePaginationContainer(container);
            }, 0);
        });

        var observer = new MutationObserver(function (mutations) {
            mutations.forEach(function (mutation) {
                mutation.addedNodes.forEach(function (node) {
                    if (node.nodeType !== 1) return;
                    if (node.querySelectorAll) applyPaginationTheme(node);
                });
                if (mutation.type === "childList" && mutation.target && mutation.target.nodeType === 1) {
                    applyPaginationTheme(mutation.target);
                }
            });
        });

        observer.observe(document.body, { childList: true, subtree: true });
    });
})();
