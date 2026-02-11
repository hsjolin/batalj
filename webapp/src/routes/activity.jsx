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
import { motion, AnimatePresence } from "framer-motion";

// Helper functions for time formatting (mm:ss:ms format)
function secondsToTimeString(totalSeconds) {
    if (!totalSeconds || totalSeconds === 0) return "";
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = Math.floor(totalSeconds % 60);
    const milliseconds = Math.round((totalSeconds % 1) * 100);
    return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}:${String(milliseconds).padStart(2, '0')}`;
}

function timeStringToSeconds(timeString) {
    if (!timeString) return 0;

    const singleValue = Number.isInteger(Number(timeString))
        && timeString.length <= 2;

    if (singleValue) {
        return parseInt(timeString);
    }

    const result = timeString.match(/(?:([0-9]{2})[ ,.:;]?)(?:([0-9]{2})[ ,.:;]?)?(?:([0-9]{2}))?/);
    const parts = [0, 0, 0];

    if (result) {
        for (let i = 1; i < result.length; i++) {
            const strVal = result[i];
            parts[i - 1] = parseInt(strVal) || 0;
        }
    }

    const minutes = parts[0];
    const seconds = parts[1];
    const milliseconds = parts[2];

    return minutes * 60 + seconds + (milliseconds / 100);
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
            adjustment: score?.adjustment,
            time1: score?.time1,
            time2: score?.time2,
            scoreId: score?._id
        };
    });

    // Sort contacts based on activity type
    contactsWithScore.sort((a, b) => {
        const resultA = (a.result + a.adjustment || 0) ?? null;
        const resultB = (b.result + + a.adjustment || 0) ?? null;

        // Contacts without results go to the end
        if (resultA === null && resultB === null) return 0;
        if (resultA === null) return 1;
        if (resultB === null) return -1;

        // Sort based on activity type
        switch (activity.activityType) {
            case "TIME_SHORT_BETTER":
            case "POINTS_LOW_BETTER":
                // Lower is better
                return resultA - resultB;
            case "TIME_MATCHING":
                // Closer to 0 difference is better
                const diffA = Math.abs((a.time1 || 0) - (a.time2 || 0));
                const diffB = Math.abs((b.time1 || 0) - (b.time2 || 0));
                return diffA - diffB;
            case "CLOSEST_WINS":
                // Closer to target is better
                if (activity.targetValue === undefined) return 0;
                const distA = Math.abs(resultA - activity.targetValue);
                const distB = Math.abs(resultB - activity.targetValue);
                return distA - distB;
            case "TIME_LONG_BETTER":
            case "POINTS_HIGH_BETTER":
            default:
                // Higher is better
                return resultB - resultA;
        }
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
            evnt => {
                if (evnt.message === "score") {
                    revalidator.revalidate();
                }
            }
        );

        return () => {
            removeWebsocketListener(listenerRef);
        };
    }, [params.activityId]);

    if (isEditMode) {
        contactsWithScore.sort((a, b) => {
            const nameA = a.first ?? a.last ?? "";
            const nameB = b.first ?? b.last ?? "";

            return nameA.localeCompare(nameB, "sv");
        });
    }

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
                    ? <ContactList contacts={contactsWithScore} activity={activity} isEditMode={isEditMode} />
                    : (" ")}

                <div className="page-actions">
                    <Form>
                        <button
                            type="button"
                            className="icon-button"
                            onClick={() => {
                                setIsEditMode(!isEditMode);
                                revalidator.revalidate();
                            }}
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

async function submitScore(result, time1, time2, adjustment, scoreId, contactId, param) {
    const params = { ...param, ...{ scoreId, contactId } };
    const data = {};

    if (result !== null) data.result = result;
    if (time1 !== null) data.time1 = time1;
    if (time2 !== null) data.time2 = time2;
    if (adjustment !== null) data.adjustment = adjustment;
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
        case "CLOSEST_WINS":
            return "Närmast vinner";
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

    // Timer tick effect (updates every 10ms for centisecond precision)
    useEffect(() => {
        if (isRunning) {
            const interval = setInterval(() => {
                setTimeSeconds(prev => {
                    const newTime = prev + 0.01;
                    setDisplayTime(secondsToTimeString(newTime));
                    return newTime;
                });
            }, 10);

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
                inputMode="numeric"
                pattern="[0-9:]*"
                value={displayTime}
                onChange={handleManualChange}
                onBlur={handleManualBlur}
                placeholder="mm:ss:ms"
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

function ContactList({ contacts, activity, isEditMode }) {
    return (
        <div>
            <ul>
                <AnimatePresence>
                    {contacts.map(contact => {
                        return isEditMode ? (
                            <li key={contact._id}>
                                <ContactResult contact={contact} activity={activity} isEditMode={isEditMode} />
                            </li>
                        ) : (
                            <motion.li
                                key={contact._id}
                                layout
                                initial={{ opacity: 0, y: -10 }}
                                animate={{ opacity: 1, y: 0 }}
                                transition={{ duration: 0.4 }}
                            >
                                <ContactResult contact={contact} activity={activity} isEditMode={isEditMode} />
                            </motion.li>
                        );
                    })}
                </AnimatePresence>
            </ul>
        </div>
    );
}

function ContactResult({ contact, activity, isEditMode }) {
    const activityType = activity.activityType;
    const [result, setResult] = useState(contact.result ?? "");
    const [adjustment, setAdjustment] = useState(contact.adjustment ?? "");
    const params = useParams();

    const isTimeMatching = activityType === "TIME_MATCHING";
    const isTimeActivity = activityType === "TIME_LONG_BETTER" || activityType === "TIME_SHORT_BETTER";
    const isClosestWins = activityType === "CLOSEST_WINS";

    // Update state when contact data changes (e.g., when switching activities)
    useEffect(() => {
        setResult(contact.result ?? "");
        setAdjustment(contact.adjustment ?? "");
    }, [contact.result, contact.adjustment]);

    // Auto-save function with debounce for non-timer inputs (points activities)
    useEffect(() => {
        if (!isEditMode || isTimeActivity || isTimeMatching) return;

        const timer = setTimeout(async () => {
            const hasResultChange = result !== "" && parseFloat(result) !== contact.result;
            const hasAdjustmentChange = adjustment !== "" && parseFloat(adjustment) !== contact.adjustment;

            if (hasResultChange || hasAdjustmentChange) {
                await submitScore(
                    result !== "" ? parseFloat(result) : null,
                    null,
                    null,
                    adjustment !== "" ? parseFloat(adjustment) : null,
                    contact.scoreId,
                    contact._id,
                    params
                );
            }
        }, 1000);

        return () => clearTimeout(timer);
    }, [result, adjustment, isTimeActivity, isTimeMatching, isEditMode]);

    // Save function for timer
    const handleTimerSave = async (seconds) => {
        await submitScore(
            seconds,
            null,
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
            null,
            contact.scoreId,
            contact._id,
            params
        );
    };

    const handleAdjustmentSave = async () => {
        await submitScore(
            null,
            null,
            null,
            adjustment !== "" ? parseFloat(adjustment) : 0,
            contact.scoreId,
            contact._id,
            params
        );
    };

    const handleTimerChange = (seconds) => {
        setResult(seconds);
    };

    // Calculate total with adjustment
    const getTotal = () => {
        const baseResult = contact.result || 0;
        const adj = contact.adjustment || 0;
        return baseResult + adj;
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
                        <>
                            <p>Tid: {secondsToTimeString(contact.result || 0)}</p>
                            {contact.adjustment !== undefined && contact.adjustment !== 0 && (
                                <>
                                    <p>Tillägg: {contact.adjustment > 0 ? '+' : ''}{secondsToTimeString(contact.adjustment)}</p>
                                    <p><strong>Total: {secondsToTimeString(getTotal())}</strong></p>
                                </>
                            )}
                        </>
                    ) : isTimeMatching ? (
                        <>
                            <p>Tid 1: {secondsToTimeString(contact.time1 || 0)}</p>
                            <p>Tid 2: {secondsToTimeString(contact.time2 || 0)}</p>
                            <p>Skillnad: {timeDiff} {timeDiff == 1 ? "sekund" : "sekunder"}</p>
                        </>
                    ) : isClosestWins ? (
                        <>
                            <p>Gissning: {contact.result || '-'}</p>
                            {activity.targetValue !== undefined && (
                                <p>Avstånd: {contact.result ? Math.abs(contact.result - activity.targetValue) : '-'}</p>
                            )}
                        </>
                    ) : (
                        <>
                            <p>Resultat: {contact.result || '-'}</p>
                            {contact.adjustment !== undefined && contact.adjustment !== 0 && (
                                <>
                                    <p>Tillägg: {contact.adjustment > 0 ? '+' : ''}{contact.adjustment}</p>
                                    <p><strong>Total: {getTotal()}</strong></p>
                                </>
                            )}
                        </>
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
                    <>
                        <Timer
                            value={contact.result || 0}
                            onChange={handleTimerChange}
                            onSave={handleTimerSave}
                        />
                        <p>
                            Tillägg (sek): <input
                                name="adjustment"
                                type="number"
                                step="0.01"
                                inputMode="decimal"
                                value={adjustment}
                                onChange={(e) => setAdjustment(e.target.value)}
                                onBlur={handleAdjustmentSave}
                                placeholder="0"
                                style={{ width: '80px' }}
                            />
                        </p>
                    </>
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
                ) : isClosestWins ? (
                    <p>
                        Gissning: <input
                            name="result"
                            type="number"
                            step="0.01"
                            inputMode="decimal"
                            value={result}
                            onChange={(e) => setResult(e.target.value)}
                        />
                    </p>
                ) : (
                    <>
                        <p>
                            Resultat: <input
                                name="result"
                                type="number"
                                step="0.01"
                                inputMode="decimal"
                                value={result}
                                onChange={(e) => setResult(e.target.value)}
                            />
                        </p>
                        <p>
                            Tillägg: <input
                                name="adjustment"
                                type="number"
                                step="0.01"
                                inputMode="decimal"
                                value={adjustment}
                                onChange={(e) => setAdjustment(e.target.value)}
                                placeholder="0"
                                style={{ width: '80px' }}
                            />
                        </p>
                    </>
                )}
            </div>
        </>);
}
