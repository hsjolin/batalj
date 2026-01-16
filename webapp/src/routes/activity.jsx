import {
    Form,
    useLoaderData,
    useParams,
    useRevalidator
} from "react-router-dom";

import {
    getActivity,
    updateActivity,
    getContacts,
    getScores,
    updateScore,
    createScore
} from "../api";
import { useEffect, useState } from "react";
import { addWebsocketListener, removeWebsocketListener } from "../websocket";

// Helper functions for time formatting
function secondsToTimeString(totalSeconds) {
    if (!totalSeconds || totalSeconds === 0) return "";
    const hours = Math.floor(totalSeconds / 3600);
    const minutes = Math.floor((totalSeconds % 3600) / 60);
    const seconds = Math.floor(totalSeconds % 60);
    return `${String(hours).padStart(2, '0')}:${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
}

function timeStringToSeconds(timeString) {
    if (!timeString) return 0;
    const parts = timeString.split(':');
    if (parts.length !== 3) return 0;
    const hours = parseInt(parts[0]) || 0;
    const minutes = parseInt(parts[1]) || 0;
    const seconds = parseInt(parts[2]) || 0;
    return hours * 3600 + minutes * 60 + seconds;
}

export async function loader({ params }) {
    // Fetch activity, contacts, and scores from API
    const [activity, contacts, scores] = await Promise.all([
        getActivity(params.groupSlug, params.competitionId, params.activityId),
        getContacts(params.groupSlug),
        getScores(params.groupSlug, params.competitionId, params.activityId)
    ]);

    if (!activity || !contacts) {
        throw new Response("Grenen hittades inte", {
            status: 404,
            statusText: "Grenen hittades inte"
        });
    }

    document.title = `${window.documentTitle}: ${activity.name}`;
    const contactsWithScore = contacts.map(contact => {
        const score = scores.find(score => score.contactId === contact._id);
        return {
            ...contact,
            score: score?.score,
            result: score?.result,
            time1: score?.time1,
            time2: score?.time2,
            scoreId: score?._id
        };
    });

    // Sort by score (highest first), contacts without score at the end
    contactsWithScore.sort((a, b) => {
        const scoreA = a.score ?? -Infinity;
        const scoreB = b.score ?? -Infinity;
        return scoreB - scoreA;
    });
    return { activity, contactsWithScore };
}

export async function action({ request, params }) {
    const formData = await request.formData();
    const intent = formData.get("intent");
    const scoreId = formData.get("scoreId");
    const contactId = formData.get("contactId");

    switch (intent) {
        case "submit-score":
            const result = formData.get("result");
            const time1 = formData.get("time1");
            const time2 = formData.get("time2");
            return await submitScore(
                result ? parseFloat(result) : null,
                time1 ? parseFloat(time1) : null,
                time2 ? parseFloat(time2) : null,
                scoreId,
                contactId,
                params
            );
        case "update-activity":
            return await updateActivity(params, { name: formData.get("name") });
    }
}

export default function Activity() {
    const { activity, contactsWithScore } = useLoaderData();
    const params = useParams();
    const revalidator = useRevalidator();
    const [isEditMode, setIsEditMode] = useState(false);

    useEffect(() => {
        // Revalidate when switching activities
        revalidator.revalidate();

        const listenerRef = addWebsocketListener("activity", params.groupSlug,
            async evnt => {
                if (evnt.type === "message" && (
                    evnt.message === "score" ||
                    evnt.message === "activity")
                ) {
                    revalidator.revalidate();
                }
            }
        );

        return () => {
            removeWebsocketListener(listenerRef);
        };
    }, [params.activityId]);

    return (
        <div id="activity">
            <div>
                <div className="activity-header">
                    <span className="material-icons activity-icon">sports_score</span>
                    <h1>
                        {activity.name ? (
                            <>
                                {activity.name}
                            </>
                        ) : (
                            <i>Gren utan namn</i>
                        )}
                    </h1>
                </div>

                {activity.notes && <p>{activity.notes}</p>}

                <p><em>Typ: {getActivityTypeLabel(activity.activityType)}</em></p>

                {contactsWithScore
                    ? <ContactList contacts={contactsWithScore} activityType={activity.activityType} isEditMode={isEditMode} />
                    : (" ")}

                <div className="page-actions">
                    <Form>
                        <button
                            type="button"
                            className="icon-button"
                            onClick={() => setIsEditMode(!isEditMode)}
                            title={isEditMode ? "Lås sidan" : "Lås upp för redigering"}>
                            <span className="material-icons">
                                {isEditMode ? 'lock_open' : 'lock'}
                            </span>
                        </button>
                    </Form>
                    {isEditMode && (
                        <>
                            <Form action="edit">
                                <button type="submit" className="icon-button" title="Redigera gren">
                                    <span className="material-icons">edit</span>
                                </button>
                            </Form>
                            <Form
                                method="post"
                                action="destroy"
                                onSubmit={(e) => {
                                    if (!confirm(`Vill du verkligen ta bort ${activity.name ?? ""}`)) {
                                        e.preventDefault();
                                    }
                                }}>
                                <button type="submit" className="icon-button delete" title="Ta bort gren">
                                    <span className="material-icons">delete</span>
                                </button>
                            </Form>
                        </>
                    )}
                </div>
            </div>
        </div>
    );
}

async function submitScore(result, time1, time2, scoreId, contactId, param) {
    const params = { ...param, ...{ scoreId, contactId } };
    const data = {};

    if (result !== null) data.result = result;
    if (time1 !== null) data.time1 = time1;
    if (time2 !== null) data.time2 = time2;
    data.contactId = contactId;

    if (!scoreId) {
        const score = await createScore(params, data);
        return score;
    }

    return await updateScore(params, data);
}

function getActivityTypeLabel(activityType) {
    switch (activityType) {
        case "TIME_LONG_BETTER":
            return "Tid (längre är bättre)";
        case "TIME_SHORT_BETTER":
            return "Tid (kortare är bättre)";
        case "TIME_MATCHING":
            return "Tidsmatchning";
        case "POINTS_HIGH_BETTER":
            return "Poäng (högre är bättre)";
        case "POINTS_LOW_BETTER":
            return "Poäng (lägre är bättre)";
        default:
            return activityType;
    }
}

function Timer({ value, onChange, onSave }) {
    const [isRunning, setIsRunning] = useState(false);
    const [timeSeconds, setTimeSeconds] = useState(value || 0);
    const [displayTime, setDisplayTime] = useState(secondsToTimeString(value || 0));

    // Update display when value prop changes (e.g., from websocket)
    useEffect(() => {
        if (!isRunning) {
            setTimeSeconds(value || 0);
            setDisplayTime(secondsToTimeString(value || 0));
        }
    }, [value, isRunning]);

    // Timer tick effect
    useEffect(() => {
        if (isRunning) {
            const interval = setInterval(() => {
                setTimeSeconds(prev => {
                    const newTime = prev + 1;
                    setDisplayTime(secondsToTimeString(newTime));
                    return newTime;
                });
            }, 1000);

            return () => clearInterval(interval);
        }
    }, [isRunning, onSave]);

    const handleStart = () => {
        // Confirm if there's already a time set
        if (timeSeconds > 0) {
            if (!confirm("Det finns redan en tid inställd. Vill du starta om från denna tid?")) {
                return;
            }
        }
        setIsRunning(true);
    };

    const handleStop = () => {
        setIsRunning(false);
        onSave(timeSeconds);
    };

    const handleReset = () => {
        // Confirm if there's already a time set
        if (timeSeconds > 0) {
            if (!confirm("Vill du nollställa tidtagaren?")) {
                return;
            }
        }
        setIsRunning(false);
        setTimeSeconds(0);
        setDisplayTime("00:00:00");
        onSave(0);
    };

    const handleManualChange = (e) => {
        const newValue = e.target.value;
        setDisplayTime(newValue);
    };

    const handleManualBlur = () => {
        const seconds = timeStringToSeconds(displayTime);
        setTimeSeconds(seconds);
        setDisplayTime(secondsToTimeString(seconds));
        onChange(seconds);
        onSave(seconds);
    };

    return (
        <div className="timer-container">
            <input
                type="text"
                value={displayTime}
                onChange={handleManualChange}
                onBlur={handleManualBlur}
                placeholder="HH:mm:ss"
                className="timer-input"
                disabled={isRunning}
            />
            <div className="timer-buttons">
                {!isRunning ? (
                    <button type="button" onClick={handleStart} className="timer-button start">
                        <span className="material-icons">play_arrow</span>
                    </button>
                ) : (
                    <button type="button" onClick={handleStop} className="timer-button stop">
                        <span className="material-icons">stop</span>
                    </button>
                )}
                <button type="button" onClick={handleReset} className="timer-button reset">
                    <span className="material-icons">refresh</span>
                </button>
            </div>
        </div>
    );
}

function ContactList({ contacts, activityType, isEditMode }) {
    return (
        <div>
            <ul>
                {contacts.map(contact => {
                    return (
                        <li key={contact._id} >
                            <ContactResult contact={contact} activityType={activityType} isEditMode={isEditMode} />
                        </li>
                    );
                })}
            </ul>
        </div>
    );
}

function ContactResult({ contact, activityType, isEditMode }) {
    const score = contact.score ?? 0;
    const [result, setResult] = useState(contact.result ?? "");
    const params = useParams();

    const isTimeMatching = activityType === "TIME_MATCHING";
    const isTimeActivity = activityType === "TIME_LONG_BETTER" || activityType === "TIME_SHORT_BETTER";

    // Update state when contact data changes (e.g., when switching activities)
    useEffect(() => {
        setResult(contact.result ?? "");
    }, [contact.result]);

    // Auto-save function with debounce for non-timer inputs (points activities)
    useEffect(() => {
        if (!isEditMode || isTimeActivity || isTimeMatching) return; // Only for edit mode and points activities

        const timer = setTimeout(async () => {
            // Only save if there's actual data to save
            const hasResult = result !== "" && result !== contact.result;

            if (hasResult) {
                await submitScore(
                    result !== "" ? parseFloat(result) : null,
                    null,
                    null,
                    contact.scoreId,
                    contact._id,
                    params
                );
            }
        }, 1000); // Wait 1 second after user stops typing

        return () => clearTimeout(timer);
    }, [result, isTimeActivity, isTimeMatching, isEditMode]);

    // Save function for timer
    const handleTimerSave = async (seconds) => {
        await submitScore(
            seconds,
            null,
            null,
            contact.scoreId,
            contact._id,
            params
        );
    };

    const handleTimer1Save = async (seconds) => {
        await submitScore(
            null,
            seconds,
            null,
            contact.scoreId,
            contact._id,
            params
        );
    };

    const handleTimer2Save = async (seconds) => {
        await submitScore(
            null,
            null,
            seconds,
            contact.scoreId,
            contact._id,
            params
        );
    };

    const handleTimerChange = (seconds) => {
        setResult(seconds);
    };

    // If not in edit mode, just display the information
    if (!isEditMode) {
        const timeDiff = isTimeMatching
            ? Math.abs(Math.abs(contact.time1 || 0) - Math.abs(contact.time2 || 0))
            : 0;

        return (
            <>
                <p>
                    <b>{contact.first}{contact.last ? ` ${contact.last}` : ""}</b>
                </p>
                <div className="result-display">
                    {isTimeActivity ? (
                        <p>Tid: {secondsToTimeString(contact.result || 0)}</p>
                    ) : isTimeMatching ? (
                        <>
                            <p>Tid 1: {secondsToTimeString(contact.time1 || 0)}</p>
                            <p>Tid 2: {secondsToTimeString(contact.time2 || 0)}</p>
                            <p>Skillnad: {timeDiff} {timeDiff == 1 ? "sekund" : "sekunder"}</p>
                        </>
                    ) : (
                        <p>Resultat: {contact.result || '-'}</p>
                    )}
                </div>
            </>
        );
    }

    return (
        <>
            <p>
                <b>{contact.first}{contact.last ? ` ${contact.last}` : ""}</b>
            </p>
            <div>
                {isTimeActivity ? (
                    <Timer
                        value={contact.result || 0}
                        onChange={handleTimerChange}
                        onSave={handleTimerSave}
                    />
                ) : isTimeMatching ? (
                    <>
                        <div>
                            <label>Tid 1:</label>
                            <Timer
                                value={contact.time1 || 0}
                                onChange={() => { }}
                                onSave={handleTimer1Save}
                            />
                        </div>
                        <div>
                            <label>Tid 2:</label>
                            <Timer
                                value={contact.time2 || 0}
                                onChange={() => { }}
                                onSave={handleTimer2Save}
                            />
                        </div>
                    </>
                ) : (
                    <p>
                        Resultat: <input
                            name="result"
                            type="number"
                            step="0.01"
                            value={result}
                            onChange={(e) => setResult(e.target.value)}
                        />
                    </p>
                )}
            </div>
        </>);
}
