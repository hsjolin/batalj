import { host, baseUri, assureResponse } from "./config.js";
import { get, set } from "./cache.js";

export async function create(key, uri, extra) {
  const res = await fetch(`${host}${baseUri}${uri}`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    credentials: "include",
    body: JSON.stringify(extra ?? {})
  });

  assureResponse(res);

  const newItem = await res.json();
  let items = await get(key) ?? [];
  items.unshift(newItem);
  await set(key, items);
  return newItem;
}

export async function update(key, id, uri, updates) {
  const items = await get(key);
  let item = items.find(item => item._id === id);
  if (!item) {
    throw new Error(`No ${key} item found for ${id}`);
  }

  const res = await fetch(`${host}${baseUri}${uri}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    credentials: "include",
    body: JSON.stringify(updates)
  });

  assureResponse(res);

  Object.assign(item, updates);
  set(key, items);

  return item;
}

export async function deleteItem(uri) {
  const res = await fetch(`${host}${baseUri}${uri}`, {
    method: "DELETE",
    headers: {
      "Content-Type": "application/json",
    },
    credentials: "include",
  });

  assureResponse(res);
  return true;
}
