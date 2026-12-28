var KruzicSDKPlugin = {
    $KruzicState: {
        initialized: false,
        unityInstance: null,

        getUnityInstance: function() {
            if (this.unityInstance) return this.unityInstance;

            // Try different Unity instance locations
            if (typeof Module !== 'undefined' && Module.SendMessage) {
                this.unityInstance = Module;
                return Module;
            }
            if (typeof unityInstance !== 'undefined' && unityInstance.SendMessage) {
                this.unityInstance = unityInstance;
                return unityInstance;
            }
            if (typeof gameInstance !== 'undefined' && gameInstance.SendMessage) {
                this.unityInstance = gameInstance;
                return gameInstance;
            }
            if (window.unityInstance && window.unityInstance.SendMessage) {
                this.unityInstance = window.unityInstance;
                return window.unityInstance;
            }

            console.warn('[Kruzic SDK] Unity instance not found');
            return null;
        },

        // Room messages and state are any JSON; JsonUtility reads them only as strings
        roomJson: function(d) {
            if (!d || typeof d !== 'object' || Array.isArray(d)) return d;
            var out = {};
            for (var k in d) out[k] = d[k];
            if ('state' in d && ('hostId' in d || Object.keys(d).length === 1)) out.state = JSON.stringify(d.state === undefined ? null : d.state);
            if ('from' in d && 'type' in d && 'data' in d) out.data = JSON.stringify(d.data === undefined ? null : d.data);
            return out;
        },

        init: function() {
            if (this.initialized) return;
            this.initialized = true;

            window.addEventListener('message', function(event) {
                var data = event.data;
                if (typeof data === 'string') {
                    try { data = JSON.parse(data); } catch (e) { return; }
                }
                if (!data || (data.type !== 'RESPONSE' && data.type !== 'EVENT')) return;

                var unity = KruzicState.getUnityInstance();
                if (!unity) {
                    console.error('[Kruzic SDK] Cannot forward response - Unity instance not found');
                    return;
                }

                if (data.type === 'EVENT') {
                    var payload = KruzicState.roomJson(data.data);
                    // Unity expects data as a JSON string, like responses
                    unity.SendMessage('KruzicSDK', 'OnEventReceived', JSON.stringify({
                        event: data.event,
                        data: payload !== undefined ? JSON.stringify(payload) : null
                    }));
                    return;
                }

                try {
                    // Unity expects data field as JSON string, not object
                    var responseForUnity = {
                        type: data.type,
                        requestId: data.requestId,
                        success: data.success,
                        // 0, false and "" are answers too (a saved value can be any of them)
                        data: data.data != null ? JSON.stringify(KruzicState.roomJson(data.data)) : null,
                        error: data.error
                    };
                    var responseJson = JSON.stringify(responseForUnity);
                    unity.SendMessage('KruzicSDK', 'OnMessageReceived', responseJson);
                } catch (e) {
                    console.error('[Kruzic SDK] Error forwarding response:', e);
                }
            });
        }
    },

    KruzicSendMessage: function(typePtr, requestId, payloadPtr) {
        KruzicState.init();

        var type = UTF8ToString(typePtr);
        var payloadStr = UTF8ToString(payloadPtr);
        var payload = null;

        if (payloadStr && payloadStr.length > 0) {
            try {
                payload = JSON.parse(payloadStr);
            } catch (e) {
                console.error('[Kruzic SDK] Failed to parse payload:', e);
            }
        }

        var message = {
            type: type,
            requestId: requestId,
            payload: payload
        };

        try {
            window.parent.postMessage(message, '*');
        } catch (e) {
            console.error('[Kruzic SDK] Failed to send message:', e);
        }
    },

    KruzicNotifyReady: function() {
        KruzicState.init();
        KruzicState.unityInstance = KruzicState.getUnityInstance();

        var message = {
            type: 'GAME_READY',
            requestId: 0
        };

        try {
            window.parent.postMessage(message, '*');
        } catch (e) {
            console.error('[Kruzic SDK] Failed to send ready message:', e);
        }
    },

    KruzicIsInIframe: function() {
        try {
            return window.self !== window.top;
        } catch (e) {
            return true;
        }
    },

    // For WebSafeArea.c: takes the notch and bars out of Unity's safe area (floats x, y, width, height from the bottom left).
    // env() is the browser's own value; the Kružić app gives the same as variables, for pages without viewport-fit=cover.
    KruzicTrimSafeArea: function(rect) {
        var probe = document.getElementById('kruzic-safe-area');
        if (!probe) {
            probe = document.createElement('div');
            probe.id = 'kruzic-safe-area';
            probe.style.cssText = 'position:fixed;top:0;left:0;visibility:hidden;pointer-events:none;' +
                ['top', 'right', 'bottom', 'left'].map(function(side) {
                    return 'padding-' + side + ':max(env(safe-area-inset-' + side + ',0px),var(--kruzic-safe-area-inset-' + side + ',0px))';
                }).join(';');
            document.body.appendChild(probe);
        }
        var canvas = Module['canvas'];
        var box = canvas.getBoundingClientRect();
        if (!box.width || !box.height) return;
        var css = getComputedStyle(probe);
        var i = rect >> 2;
        // Before Unity's first frame the canvas still has the browser's default size, but the engine already knows the real one
        var width = Math.max(canvas.width, HEAPF32[i] + HEAPF32[i + 2]), height = Math.max(canvas.height, HEAPF32[i + 1] + HEAPF32[i + 3]);
        var sx = width / box.width, sy = height / box.height;
        // The tighter of the two, so nothing is counted twice if Unity reports the notch itself
        var left = Math.max(HEAPF32[i], (parseFloat(css.paddingLeft) - box.left) * sx);
        var bottom = Math.max(HEAPF32[i + 1], (parseFloat(css.paddingBottom) - (window.innerHeight - box.bottom)) * sy);
        var right = Math.min(HEAPF32[i] + HEAPF32[i + 2], width - (parseFloat(css.paddingRight) - (window.innerWidth - box.right)) * sx);
        var top = Math.min(HEAPF32[i + 1] + HEAPF32[i + 3], height - (parseFloat(css.paddingTop) - box.top) * sy);
        HEAPF32[i] = left;
        HEAPF32[i + 1] = bottom;
        HEAPF32[i + 2] = right - left;
        HEAPF32[i + 3] = top - bottom;
    }
};

autoAddDeps(KruzicSDKPlugin, '$KruzicState');
mergeInto(LibraryManager.library, KruzicSDKPlugin);
