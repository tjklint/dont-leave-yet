// Don't Leave Yet: web player notice.
// During the credits of a movie with a mid- or post-credits scene, shows a short notice and
// renames the skip button so you know whether Skip stops at the scene.
(function () {
    'use strict';

    if (window.__dontLeaveYet) {
        return;
    }
    window.__dontLeaveYet = true;

    var NOTICE_MS = 8000; // as long as Jellyfin shows its skip button
    var state = { itemId: null, notice: null, offset: 0, shown: false, lastPos: null, observed: null };

    function api() {
        return window.ApiClient;
    }

    function reset() {
        state.itemId = null;
        state.notice = null;
        state.offset = 0;
        state.shown = false;
        state.lastPos = null;
        hideNotice(true);
    }

    function video() {
        return document.querySelector('video.htmlvideoplayer') || document.querySelector('.videoPlayerContainer video');
    }

    // Playback reports carry the item id and the real position. The video element's own clock can
    // start at the seek point when transcoding, so keep the difference.
    function onReport(info) {
        if (!info || !info.ItemId) {
            return;
        }

        if (info.ItemId !== state.itemId) {
            reset();
            state.itemId = info.ItemId;
            load(info.ItemId);
        }

        var v = video();
        if (v && typeof info.PositionTicks === 'number') {
            state.offset = info.PositionTicks / 1e7 - v.currentTime;
        }
    }

    function load(itemId) {
        var client = api();
        if (!client) {
            return;
        }

        client.ajax({ type: 'GET', url: client.getUrl('DontLeaveYet/Playback/' + itemId), dataType: 'json' })
            .then(function (notice) {
                if (state.itemId === itemId && notice && typeof notice === 'object') {
                    state.notice = notice;
                }
            })
            .catch(function () {
                // 204 (no scene) or the plugin is off.
            });
    }

    function patch() {
        var client = api();
        if (!client) {
            return false;
        }

        var proto = Object.getPrototypeOf(client);
        if (proto.__dontLeaveYet) {
            return true;
        }
        proto.__dontLeaveYet = true;

        ['reportPlaybackStart', 'reportPlaybackProgress'].forEach(function (name) {
            var original = proto[name];
            if (typeof original !== 'function') {
                return;
            }
            proto[name] = function (info) {
                try {
                    onReport(info);
                } catch (e) {
                    console.warn('[DontLeaveYet]', e);
                }
                return original.apply(this, arguments);
            };
        });

        var stopped = proto.reportPlaybackStopped;
        if (typeof stopped === 'function') {
            proto.reportPlaybackStopped = function () {
                reset();
                return stopped.apply(this, arguments);
            };
        }

        return true;
    }

    // ---- notice ----

    // When Jellyfin shows its skip button, the button itself carries the message ("Skip to the
    // scene"). When it doesn't (no credits segment), show the message in the same spot, styled like
    // the button. It must not use the skip-button class itself: Jellyfin finds its button with
    // querySelector('.skip-button') and would take ours over.
    var hideTimer = null;
    var COPIED = ['backgroundColor', 'backgroundImage', 'color', 'border', 'borderRadius', 'boxShadow',
        'backdropFilter', 'padding', 'fontFamily', 'fontSize', 'fontWeight', 'letterSpacing', 'lineHeight',
        'marginRight', 'gap'];

    function realSkipButtonVisible() {
        var b = document.querySelector('.skip-button');
        return !!b && !b.classList.contains('hide') && !b.classList.contains('skip-button-hidden');
    }

    // Measures the theme's skip button with a throwaway copy (added and removed in one go, so
    // Jellyfin never sees it).
    function buttonStyle() {
        var probe = document.createElement('div');
        probe.className = 'skip-button-container';
        probe.style.visibility = 'hidden';
        var button = document.createElement('button');
        button.className = 'skip-button emby-button';
        button.textContent = 'x';
        probe.appendChild(button);
        document.body.appendChild(probe);
        var cs = getComputedStyle(button);
        var style = {};
        COPIED.forEach(function (k) { style[k] = cs[k]; });
        var bottom = getComputedStyle(probe).bottom;
        probe.remove();
        return { button: style, bottom: bottom };
    }

    function showNotice() {
        var n = state.notice;
        if (!n || !n.Message || realSkipButtonVisible()) {
            return; // no message in spoiler-safe mode
        }

        var container = document.querySelector('.dly-pill-container');
        if (!container) {
            var look = buttonStyle();
            container = document.createElement('div');
            container.className = 'dly-pill-container';
            container.style.cssText = 'position:fixed;left:0;right:0;pointer-events:none;z-index:10000;display:flex';
            container.style.bottom = look.bottom || '8rem';
            var pill = document.createElement('div');
            pill.className = 'dly-pill';
            pill.setAttribute('role', 'status');
            pill.setAttribute('aria-live', 'polite');
            Object.keys(look.button).forEach(function (k) { pill.style[k] = look.button[k]; });
            pill.style.display = 'flex';
            pill.style.alignItems = 'center';
            pill.style.width = 'fit-content';
            pill.style.whiteSpace = 'nowrap';
            pill.style.marginLeft = 'auto'; // right-aligned like the button (the copied value is in pixels)
            pill.style.opacity = '0';
            pill.style.transition = 'opacity .2s ease-out';
            container.appendChild(pill);
            document.body.appendChild(container);
        }

        var el = container.firstChild;
        el.textContent = n.Message;
        requestAnimationFrame(function () {
            el.style.opacity = '1';
        });
        clearTimeout(hideTimer);
        hideTimer = setTimeout(function () {
            hideNotice(false);
        }, NOTICE_MS);
    }

    function hideNotice(remove) {
        clearTimeout(hideTimer);
        var container = document.querySelector('.dly-pill-container');
        if (!container) {
            return;
        }
        if (remove) {
            container.remove();
        } else {
            container.firstChild.style.opacity = '0';
        }
    }

    // ---- skip button ----

    function nextSceneAfter(pos) {
        var scenes = state.notice.Scenes || [];
        for (var i = 0; i < scenes.length; i++) {
            if (scenes[i].StartSec > pos + 0.5) {
                return scenes[i];
            }
        }
        return null;
    }

    function wantedLabel(pos) {
        var n = state.notice;
        if (!n || !n.SkipLabel || n.CreditsStartSec == null || pos == null || pos < n.CreditsStartSec - 1) {
            return null;
        }
        // With known scenes, only while one is still ahead; after the last scene the normal label is right.
        if ((n.Scenes || []).length > 0 && !nextSceneAfter(pos)) {
            return null;
        }
        var next = nextSceneAfter(pos);
        if (n.SkipLandsOnScene && next && next.Type) {
            return next.Type === 'mid' ? 'Skip to the mid-credits scene' : 'Skip to the post-credits scene';
        }
        return n.SkipLabel;
    }

    function relabel(pos) {
        var button = document.querySelector('.skip-button');
        if (!button) {
            return;
        }

        if (state.observed !== button) {
            state.observed = button;
            // Jellyfin rewrites the label when the segment changes; put ours back straight away.
            new MutationObserver(function () {
                relabel(state.lastPos);
            }).observe(button, { childList: true });
        }

        var label = wantedLabel(pos);
        var textNode = button.firstChild;
        if (!label || !textNode || textNode.nodeType !== Node.TEXT_NODE) {
            return;
        }
        if (textNode.data !== label) {
            textNode.data = label;
        }
    }

    function onTime(e) {
        var v = e.target;
        if (!(v instanceof HTMLVideoElement) || !state.notice) {
            return;
        }

        var pos = v.currentTime + state.offset;
        state.lastPos = pos;
        var n = state.notice;
        var scenes = n.Scenes || [];
        var lastStart = scenes.length > 0 ? scenes[scenes.length - 1].StartSec : Infinity;

        if (n.NoticeAtSec != null) {
            if (pos < n.NoticeAtSec - 5) {
                state.shown = false;
            } else if (!state.shown && pos >= n.NoticeAtSec && pos < lastStart) {
                state.shown = true;
                showNotice();
            }
        }

        if (realSkipButtonVisible()) {
            hideNotice(false); // the real button says it now
        }
        relabel(pos);
    }

    document.addEventListener('timeupdate', onTime, true);

    if (!patch()) {
        var tries = 0;
        var timer = setInterval(function () {
            if (patch() || ++tries > 120) {
                clearInterval(timer);
            }
        }, 500);
    }
})();
