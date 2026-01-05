import { redirect } from "react-router-dom";
import { deleteActivity } from "../api";

export async function action({ params }) {
    await deleteActivity(params);
    return redirect(`/group/${params.groupSlug}/competitions/${params.competitionId}`);
}
