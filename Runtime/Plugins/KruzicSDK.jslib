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

    // For SafeAreaPanel: how much of the canvas the notch and bars cover, as fractions: left, bottom, right, top.
    // env() is the browser's own value; the Kružić app gives the same as variables, for pages without viewport-fit=cover.
    KruzicSafeInsets: function(out) {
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
        var css = getComputedStyle(probe);
        var box = Module['canvas'].getBoundingClientRect();
        var px = [
            parseFloat(css.paddingLeft) - box.left,
            parseFloat(css.paddingBottom) - (window.innerHeight - box.bottom),
            parseFloat(css.paddingRight) - (window.innerWidth - box.right),
            parseFloat(css.paddingTop) - box.top
        ];
        for (var i = 0; i < 4; i++) {
            var size = i % 2 ? box.height : box.width;
            HEAPF32[(out >> 2) + i] = size > 0 ? Math.max(0, px[i]) / size : 0;
        }
    }
};

autoAddDeps(KruzicSDKPlugin, '$KruzicState');
mergeInto(LibraryManager.library, KruzicSDKPlugin);
