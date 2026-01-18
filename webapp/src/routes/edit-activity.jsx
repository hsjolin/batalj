import { useState } from "react";
import {
    Form,
    useLoaderData,
    redirect,
    useNavigate
} from "react-router-dom";
import { updateActivity } from "../api";

export async function action({ request, params }) {
    const formData = await request.formData();
    const updates = Object.fromEntries(formData);

    // Convert targetValue to number if present
    if (updates.targetValue) {
        updates.targetValue = parseFloat(updates.targetValue);
    }

    await updateActivity(params, updates);

    return redirect(`/group/${params.groupSlug}/competitions/${params.competitionId}/activities/${params.activityId}`);
}

export default function EditActivity() {
    const { activity } = useLoaderData();
    const navigate = useNavigate();
    const [activityType, setActivityType] = useState(activity?.activityType || 'POINTS_HIGH_BETTER');

    return (
        <Form method="post" id="activity-form">
            <p>
                <span>Namn</span>
                <input
                    placeholder="Namn"
                    aria-label="Namn"
                    type="text"
                    name="name"
                    defaultValue={activity?.name}
                />
            </p>
            <p>
                <span>Typ</span>
                <select
                    name="activityType"
                    value={activityType}
                    onChange={(e) => setActivityType(e.target.value)}>
                    <option value="TIME_LONG_BETTER">Tid (längre är bättre)</option>
                    <option value="TIME_SHORT_BETTER">Tid (kortare är bättre)</option>
                    <option value="TIME_MATCHING">Tidsmatchning</option>
                    <option value="POINTS_HIGH_BETTER">Poäng (högre är bättre)</option>
                    <option value="POINTS_LOW_BETTER">Poäng (lägre är bättre)</option>
                    <option value="CLOSEST_WINS">Närmast vinner</option>
                </select>
            </p>
            {activityType === 'CLOSEST_WINS' && (
                <p>
                    <span>Rätt svar</span>
                    <input
                        placeholder="Det korrekta värdet"
                        aria-label="Rätt svar"
                        type="number"
                        step="0.01"
                        inputMode="decimal"
                        name="targetValue"
                        defaultValue={activity?.targetValue}
                    />
                </p>
            )}
            <label>
                <span>Beskrivning</span>
                <textarea
                    name="notes"
                    defaultValue={activity?.notes}
                    rows={6}
                />
            </label>
            <p>
                <button type="submit">Spara</button>
                <button type="button" onClick={() => navigate(-1)}>Avbryt</button>
            </p>
        </Form>
    );
}
