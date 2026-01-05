import { host, baseUri, assureResponse } from "./config.js";
import { get } from "./cache.js";

export async function getGroup(groupSlug) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function createGroup(data) {
  const res = await fetch(`${host}${baseUri}/groups`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify(data),
  });

  assureResponse(res);
  return await res.json();
}

export async function updateGroup(groupSlug, updates) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify(updates),
  });

  assureResponse(res);
  return await res.json();
}

export async function getGroups() {
  return await get("groups");
}

export async function sendInvite(groupSlug, email) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/invite`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ email }),
  });

  assureResponse(res);
  return await res.json();
}

export async function getGroupStatistics(groupSlug) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/statistics`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}
