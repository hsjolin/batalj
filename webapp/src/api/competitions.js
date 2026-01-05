import { host, baseUri, assureResponse } from "./config.js";
import { get, set } from "./cache.js";
import { create, update, deleteItem } from "./helpers.js";

export async function getCompetitions(groupSlug) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function getCompetition(groupSlug, competitionId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function createCompetition(groupSlug) {
  return await create("competitions", `/groups/${groupSlug}/competitions`);
}

export async function updateCompetition(id, groupSlug, updates) {
  return await update("competitions", id, `/groups/${groupSlug}/competitions/${id}`, updates);
}

export async function deleteCompetition(id) {
  if (await deleteItem("competitions", id)) {
    let activities = (await get("activities")).filter(activity => activity.competitionId === id);
    for (let i = 0; i < activities.length; i++) {
      await deleteActivity(activities[i]._id);
    }

    let competitions = await get("competitions");
    const index = competitions.findIndex(c => c._id === id);
    competitions.splice(index, 1);
    await set("competitions", competitions);
    return true;
  }

  return false;
}

export async function getCompetitionStatistics(groupSlug, competitionId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}/statistics`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

// Import for deleteActivity
import { deleteActivity } from "./activities.js";
