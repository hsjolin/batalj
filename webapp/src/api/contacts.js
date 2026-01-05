import { host, baseUri, assureResponse } from "./config.js";
import { create, update, deleteItem } from "./helpers.js";

export async function getContacts(groupSlug) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/contacts`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function createContact(groupSlug, contact) {
  return await create("contact", `/groups/${groupSlug}/contacts`, contact);
}

export async function getContact(groupSlug, contactId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/contacts/${contactId}`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function updateContact(id, groupSlug, updates) {
  return await update("contact", id, `/groups/${groupSlug}/contacts/${id}`, updates);
}

export async function deleteContact(id, groupSlug) {
  return await deleteItem(`/groups/${groupSlug}/contacts/${id}`);
}
