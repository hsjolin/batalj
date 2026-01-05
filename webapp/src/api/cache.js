import localforage from "localforage";
import sortBy from "sort-by";
import { host } from "./config.js";
import { assureResponse } from "./config.js";

async function getOne(key, id) {
  return (await get(key))
    .find(item => item._id === id);
}

async function get(key) {
  const result = await localforage.getItem(key) ?? [];
  let items = Array.isArray(result)
    ? result
    : [result];

  if (!items) {
    items = [];
  }

  return items.sort(sortBy("createdAt"));
}

export async function synchronize(key, uri) {
  const res = await fetch(`${host}${uri}`, {
    method: "GET",
    headers: {
      "Content-Type": "application/json",
    },
    credentials: "include",
  });

  assureResponse(res);

  const items = await res.json();
  set(key, items);
}

async function set(key, data) {
  return await localforage.setItem(key, data);
}

export { get, getOne, set };
