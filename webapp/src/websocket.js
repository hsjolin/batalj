import { synchronize } from "./api";
import { wsHost } from "./api/config";

const wsContext = {};
const callbacks = [];

export function openWebsocketConnection(groupSlug) {
    if (wsContext.webSocket) {
        closeWebsocketConnection();
    }

    const webSocket = new WebSocket(createWebSocketUrlFromGroupSlug(groupSlug));

    webSocket.onopen = (e) => {
        webSocketEventCallback({
            isError: false,
            type: "open"
        });
    };

    webSocket.onclose = (e) => {
        webSocketEventCallback({
            isError: false,
            type: "close"
        });

        tryReconnect();
    };

    webSocket.onmessage = async (messageEvent) => {
        console.log("Message received", messageEvent.data);
        var messageObject = JSON.parse(messageEvent.data);
        if (!messageObject) {
            console.log(`Failed to parse a message: ${messageEvent.data}`);
        }

        // Map "event" to "activity" for backward compatibility
        const entityType = messageObject.type === "event"
            ? "activity" : messageObject.type;

        // Invalidate service worker cache before fetching new data
        if ('serviceWorker' in navigator && navigator.serviceWorker.controller) {
            navigator.serviceWorker.controller.postMessage({
                type: 'INVALIDATE_API_CACHE'
            });
            // Small delay to ensure cache is cleared before fetch
            await new Promise(resolve => setTimeout(resolve, 50));
        }

        synchronize(entityType === "activity"
            ? "activities"
            : entityType, messageObject.uri);

        webSocketEventCallback({
            isError: false,
            type: "message",
            message: entityType
        });
    };

    wsContext.webSocket = webSocket;
    wsContext.groupSlug = groupSlug;
}

function webSocketEventCallback(context) {
    const callbacksFunctions = callbacks.map(c => c.eventFunction);
    for (let i = 0; i < callbacksFunctions.length; i++) {
        callbacksFunctions[i](context);
    }
}

function tryReconnect() {
    setTimeout(() => {
        if (wsContext.webSocket.readyState == WebSocket.CONNECTING) {
            tryReconnect();
            return;
        }

        if (wsContext.webSocket.readyState == WebSocket.OPEN) {
            return;
        }

        console.log("Trying to reconnect...");
        openWebsocketConnection(wsContext.groupSlug);
    }, 1000);
}

export function closeWebsocketConnection() {
    if (wsContext.webSocket && wsContext.webSocket.readyState != WebSocket.CLOSED) {
        wsContext.webSocket.close();
        wsContext.webSocket = undefined;
    }
}

export function addWebsocketListener(key, groupSlug, eventFunction) {
    const existingCallback = callbacks.find(c => c.key === key);
    if (!existingCallback) {
        callbacks.push({
            key,
            eventFunction
        });

        if (callbacks.length == 1) {
            openWebsocketConnection(groupSlug);
        }
    }
    console.log(`addWebsocketListener: ${key}, callbacks`, callbacks);
    return key;
}

export function removeWebsocketListener(key) {
    const callback = callbacks.find(c => c.key === key);
    if (!callback) {
        return;
    }

    callbacks.splice(callbacks.indexOf(callback), 1);
    console.log(`removeWebsocketListener: ${key}, ${callbacks.length}`);
}

function createWebSocketUrlFromGroupSlug(groupSlug) {
    return `${wsHost}/${groupSlug}`;
}   