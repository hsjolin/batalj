import { host, baseUri, assureResponse } from "./config.js";
import { create, update, deleteItem } from "./helpers.js";

export async function getActivities(groupSlug, competitionId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}/activities`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function getActivity(groupSlug, competitionId, activityId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}/activities/${activityId}`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function createActivity(params) {
  return await create("activities", `/groups/${params.groupSlug}/competitions/${params.competitionId}/activities`);
}

export async function updateActivity(params, updates) {
  return await update("activities", params.activityId, `/groups/${params.groupSlug}/competitions/${params.competitionId}/activities/${params.activityId}`, updates);
}

export async function deleteActivity(id) {
  return await deleteItem("activities", id);
}

// Backward compatibility aliases
export const getEvents = getActivities;
export const getEvent = getActivity;
export const createEvent = createActivity;
export const updateEvent = updateActivity;
export const deleteEvent = deleteActivity;
