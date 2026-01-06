import { synchronize } from "./api";
import { wsHost } from "./api/config";

let webSocket;
let callbacks = [];

export function openWebsocketConnection(groupSlug) {
    if (webSocket && (
        webSocket.readyState == WebSocket.CONNECTING ||
        webSocket.readyState == WebSocket.OPEN
    )) {
        return;
    }

    webSocket = new WebSocket(createWebSocketUrlFromGroupSlug(groupSlug));
    
    webSocket.addEventListener("error", (e) => {
        webSocketEventCallback({
            isError: true,
            type: "error"
        });
    });

    webSocket.addEventListener("open", (e) => {
        console.log("Websocket connection opened", e);

        webSocketEventCallback({
            isError: false,
            type: "open"
        });
    });

    webSocket.addEventListener("close", (e) => {
        console.log("Websocket connection closed", e);
        webSocketEventCallback({
            isError: false,
            type: "close"
        });
    });

    webSocket.addEventListener("message", (messageEvent) => {
        var messageObject = JSON.parse(messageEvent.data);
        if (!messageObject) {
            console.log(`Failed to parse a message: ${messageEvent.data}`);
        }

        // Map "event" to "activity" for backward compatibility
        const entityType = messageObject.type === "event" ? "activity" : messageObject.type;
        synchronize(entityType === "activity" ? "activities" : entityType, messageObject.uri);

        webSocketEventCallback({
            isError: false,
            type: "message",
            message: entityType
        });
    });
}

function webSocketEventCallback(context) {
    const callbacksFunctions = callbacks.map(c => c.eventFunction);
    for (let i = 0; i < callbacksFunctions.length; i++) {
        callbacksFunctions[i](context);
    }
}

export function closeWebsocketConnection() {
    if (webSocket && webSocket.readyState != WebSocket.CLOSED) {
        webSocket.close();
        webSocket = undefined;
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