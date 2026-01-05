import { host, baseUri, assureResponse } from "./config.js";
import { create, update, deleteItem } from "./helpers.js";

export async function getScores(groupSlug, competitionId, activityId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}/activities/${activityId}/scores`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function getScore(groupSlug, competitionId, activityId, scoreId) {
  const res = await fetch(`${host}${baseUri}/groups/${groupSlug}/competitions/${competitionId}/activities/${activityId}/scores/${scoreId}`, {
    credentials: "include",
  });

  assureResponse(res);
  return await res.json();
}

export async function createScore(params, data) {
  return await create("score", `/groups/${params.groupSlug}/competitions/${params.competitionId}/activities/${params.activityId}/scores`, data);
}

export async function updateScore(params, updates) {
  return await update("score", params.scoreId, `/groups/${params.groupSlug}/competitions/${params.competitionId}/activities/${params.activityId}/scores/${params.scoreId}`, updates);
}

export async function deleteScore(id) {
  return await deleteItem("score", id);
}
