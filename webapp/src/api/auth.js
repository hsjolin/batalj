import { host, baseUri, assureResponse } from "./config.js";

export async function login(groupSlug, password) {
  const res = await fetch(`${host}${baseUri}/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ groupSlug, password }),
  });

  assureResponse(res);
  return await res.json();
}

export async function switchContact(contactId) {
  const res = await fetch(`${host}${baseUri}/auth/switch-contact`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ contactId }),
  });

  assureResponse(res);
  return await res.json();
}

export async function verifyToken(token) {
  const res = await fetch(`${host}${baseUri}/auth/verify-token/${token}`, {
    method: "GET",
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function logout() {
  const res = await fetch(`${host}${baseUri}/auth/logout`, {
    method: "POST",
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function getCurrentUser() {
  const res = await fetch(`${host}${baseUri}/auth/me`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}
