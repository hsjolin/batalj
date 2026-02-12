import { host, baseUri, assureResponse } from "./config.js";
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
  return await create(`/groups/${groupSlug}/competitions`);
}

export async function updateCompetition(id, groupSlug, updates) {
  return await update(`/groups/${groupSlug}/competitions/${id}`, updates);
}

export async function deleteCompetition(id, groupSlug) {
  return await deleteItem(`/groups/${groupSlug}/competitions/${id}`);
}

export async function getCompetitionStatistics(groupSlug, competitionId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}/statistics`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}
