// Don't Leave Yet: web player notice.
// During the credits of a movie with a mid- or post-credits scene, shows a short notice and
// renames the skip button so you know whether Skip stops at the scene.
(function () {
    'use strict';

    if (window.__dontLeaveYet) {
        return;
    }
    window.__dontLeaveYet = true;

    var NOTICE_MS = 10000;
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

    function style() {
        if (document.getElementById('dly-style')) {
            return;
        }
        var css = document.createElement('style');
        css.id = 'dly-style';
        css.textContent = [
            '.dly-notice{position:fixed;top:5.5em;right:1.5em;z-index:100000;display:flex;gap:.8em;align-items:center;',
            'max-width:22em;padding:.9em 1.2em;border-radius:.6em;background:rgba(16,16,16,.88);color:#fff;',
            'box-shadow:0 .3em 1.2em rgba(0,0,0,.5);border-left:.25em solid #00a4dc;font-size:1.1em;line-height:1.3;',
            'opacity:0;transform:translateY(-.5em);transition:opacity .3s ease,transform .3s ease;pointer-events:none}',
            '.dly-notice.dly-show{opacity:1;transform:none}',
            '.dly-notice .material-icons{font-size:1.8em;color:#00a4dc}',
            '.dly-notice small{display:block;opacity:.75;font-size:.8em;margin-top:.2em}'
        ].join('');
        document.head.appendChild(css);
    }

    var hideTimer = null;

    function showNotice() {
        var n = state.notice;
        if (!n) {
            return;
        }
        style();

        var el = document.querySelector('.dly-notice');
        if (!el) {
            el = document.createElement('div');
            el.className = 'dly-notice';
            el.setAttribute('role', 'status');
            el.setAttribute('aria-live', 'polite');
            document.body.appendChild(el);
        }

        el.textContent = '';
        var icon = document.createElement('span');
        icon.className = 'material-icons';
        icon.setAttribute('aria-hidden', 'true');
        icon.textContent = 'theaters';
        var text = document.createElement('div');
        text.textContent = n.Message;
        if (n.Hint) {
            var small = document.createElement('small');
            small.textContent = n.Hint;
            text.appendChild(small);
        }
        el.appendChild(icon);
        el.appendChild(text);

        requestAnimationFrame(function () {
            el.classList.add('dly-show');
        });
        clearTimeout(hideTimer);
        hideTimer = setTimeout(function () {
            hideNotice(false);
        }, NOTICE_MS);
    }

    function hideNotice(remove) {
        clearTimeout(hideTimer);
        var el = document.querySelector('.dly-notice');
        if (!el) {
            return;
        }
        el.classList.remove('dly-show');
        if (remove) {
            el.remove();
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
