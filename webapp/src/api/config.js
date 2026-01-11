import { redirect } from "react-router-dom";

export const baseUri = "/api/v1";
export const host = import.meta.env.DEV
    ? "http://localhost:3000"
    : "";
    
export const wsHost = import.meta.env.DEV
    ? "ws://localhost:3000"
    : `${window.location.protocol === 'https:' 
        ? 'wss://' 
        : 'ws://'}${window.location.host}/ws`;

export function assureResponse(res) {
  if (res.status >= 200 && res.status <= 299) {
    return;
  }

  if (res.status == 401 && window.location.pathname !== "/") {
    window.location.href = "/";
    return;
  }

  throw new Error(`Unexpected status code detected: ${res.status}`);
}
