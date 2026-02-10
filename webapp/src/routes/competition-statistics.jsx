import { useLoaderData, Form, useParams, useRevalidator } from "react-router-dom";
import { useEffect } from "react";
import { getCompetitionStatistics, getCompetition, getActivities } from "../api";
import { addWebsocketListener, removeWebsocketListener } from "../websocket";
import { motion, AnimatePresence } from "framer-motion";

export async function loader({ params }) {
    const [statistics, competition, activities] = await Promise.all([
        getCompetitionStatistics(params.groupSlug, params.competitionId),
        getCompetition(params.groupSlug, params.competitionId),
        getActivities(params.groupSlug, params.competitionId)
    ]);
    return { statistics, competition, activities };
}

export default function CompetitionStatistics() {
    const { statistics, competition, activities } = useLoaderData();
    const params = useParams();
    const revalidator = useRevalidator();

    useEffect(() => {
        const listenerRef = addWebsocketListener("competition-statistics", params.groupSlug,
            async evnt => {
                if (evnt.type === "score") {
                    revalidator.revalidate();
                }
            }
        );

        return () => {
            removeWebsocketListener(listenerRef);
        };
    }, []);


    // Statistics are already sorted by backend with tie-breaking logic
    const sortedStats = statistics;

    const getMedalIcon = (position) => {
        if (position === 1) return '🥇';
        if (position === 2) return '🥈';
        if (position === 3) return '🥉';
        if (position === 4) return '😅';
        if (position === 5) return '🎲';
        return '🤬';
    };

    return (
        <div id="statistics">
            <div className="statistics-header">
                <span className="material-icons statistics-icon">emoji_events</span>
                <h1>{competition.name}</h1>
            </div>

            {competition.notes && <p>{competition.notes}</p>}

            {sortedStats.length > 0 ? (
                <div>
                    <div className="leaderboard">
                        <table className="statistics-table">
                            <thead>
                                <tr>
                                    <th className="placement-col">Placering</th>
                                    <th className="name-col">Namn</th>
                                    <th className="points-col">Poäng</th>
                                </tr>
                            </thead>
                            <AnimatePresence>
                                {sortedStats.map((stat, index) => {
                                    const position = index + 1;
                                    const medal = getMedalIcon(position);
                                    return (
                                        <motion.tr
                                            key={stat.contactId}
                                            layout
                                            initial={{ opacity: 0, y: -10 }}
                                            animate={{ opacity: 1, y: 0 }}
                                            transition={{ duration: 0.4 }}
                                            className={position <= 3 ? `top-${position}` : ''}
                                        >
                                            <td className="placement-col">
                                                {medal ? (
                                                    <span className="medal">{medal}</span>
                                                ) : (
                                                    <span className="position-number">{position}</span>
                                                )}
                                            </td>
                                            <td className="name-col">{stat.contactName}</td>
                                            <td className="points-col">
                                                <span className="points-badge">{stat.totalPoints}</span>
                                            </td>
                                        </motion.tr>
                                    );
                                })}
                            </AnimatePresence>
                        </table>
                    </div>

                    <div className="activity-results-section">
                        <h2>
                            <span className="material-icons">sports_score</span>
                            Resultat per gren
                        </h2>
                        <div className="activity-results-by-activity">
                            {activities.map(activity => {
                                // Get all results for this activity from all contacts
                                const activityResults = sortedStats
                                    .flatMap(stat =>
                                        (stat.activityResults || [])
                                            .filter(ar => ar.activityId === activity._id)
                                            .map(ar => ({
                                                ...ar,
                                                contactName: stat.contactName,
                                                contactId: stat.contactId
                                            }))
                                    )
                                    .sort((a, b) => a.placement - b.placement);

                                return (
                                    <div key={activity._id} className="activity-result-card">
                                        <h3>
                                            <span className="material-icons">sports_score</span>
                                            {activity.name || 'Gren utan namn'}
                                        </h3>
                                        {activityResults.length > 0 ? (
                                            <div className="leaderboard">
                                                <table className="statistics-table">
                                                    <thead>
                                                        <tr>
                                                            <th className="placement-col">Placering</th>
                                                            <th className="name-col">Namn</th>
                                                            <th className="points-col">Poäng</th>
                                                        </tr>
                                                    </thead>
                                                    <AnimatePresence>
                                                        {activityResults.map((result) => (
                                                            <motion.tr
                                                                key={result.contactId}
                                                                layout
                                                                initial={{ opacity: 0, y: -10 }}
                                                                animate={{ opacity: 1, y: 0 }}
                                                                transition={{ duration: 0.4 }}
                                                                className={result.placement <= 3 ? `top-${result.placement}` : ''}
                                                            >
                                                                <td className="placement-col">
                                                                    <span className="medal">{getMedalIcon(result.placement)}</span>
                                                                </td>
                                                                <td className="name-col">{result.contactName}</td>
                                                                <td className="points-col">
                                                                    <span className="points-badge">{result.points}</span>
                                                                </td>
                                                            </motion.tr>
                                                        ))}
                                                    </AnimatePresence>
                                                </table>
                                            </div>
                                        ) : (
                                            <p className="no-results">Inga resultat ännu</p>
                                        )}
                                    </div>
                                );
                            })}
                        </div>
                    </div>

                    <div className="activity-results-section">
                        <h2>
                            <span className="material-icons">person</span>
                            Resultat per deltagare
                        </h2>
                        <div className="activity-results-by-activity">
                            {sortedStats.map((stat, index) => {
                                const position = index + 1;
                                const participantResults = (stat.activityResults || [])
                                    .map(ar => {
                                        const activity = activities.find(a => a._id === ar.activityId);
                                        return {
                                            ...ar,
                                            activityName: activity?.name || 'Gren utan namn'
                                        };
                                    });

                                return (
                                    <div key={stat.contactId} className="activity-result-card">
                                        <h3>
                                            <span className="medal">{getMedalIcon(position)}</span>
                                            {stat.contactName} ({stat.totalPoints} poäng totalt)
                                        </h3>
                                        {participantResults.length > 0 ? (
                                            <div className="leaderboard">
                                                <table className="statistics-table">
                                                    <thead>
                                                        <tr>
                                                            <th className="placement-col">Placering</th>
                                                            <th className="name-col">Gren</th>
                                                            <th className="points-col">Poäng</th>
                                                        </tr>
                                                    </thead>
                                                    <AnimatePresence>
                                                        {participantResults.map((result) => (
                                                            <motion.tr
                                                                key={result.activityId}
                                                                layout
                                                                initial={{ opacity: 0, y: -10 }}
                                                                animate={{ opacity: 1, y: 0 }}
                                                                transition={{ duration: 0.4 }}
                                                                className={result.placement <= 3 ? `top-${result.placement}` : ''}
                                                            >
                                                                <td className="placement-col">
                                                                    <span className="medal">{getMedalIcon(result.placement)}</span>
                                                                </td>
                                                                <td className="name-col">{result.activityName}</td>
                                                                <td className="points-col">
                                                                    <span className="points-badge">{result.points}</span>
                                                                </td>
                                                            </motion.tr>
                                                        ))}
                                                    </AnimatePresence>
                                                </table>
                                            </div>
                                        ) : (
                                            <p className="no-results">Inga resultat ännu</p>
                                        )}
                                    </div>
                                );
                            })}
                        </div>
                    </div>
                </div>
            ) : (
                <div className="empty-state">
                    <span className="material-icons">emoji_events</span>
                    <p>Ingen statistik tillgänglig än.</p>
                </div>
            )}
            <div className="page-actions">
                <Form action="edit">
                    <button type="submit" className="icon-button" title="Redigera tävling">
                        <span className="material-icons">edit</span>
                    </button>
                </Form>
                <Form
                    method="post"
                    onSubmit={(e) => {
                        if (!confirm(`Vill du verkligen ta bort ${competition.name ?? "tävlingen"}?`)) {
                            e.preventDefault();
                        }
                    }}>
                    <button
                        type="submit"
                        name="intent"
                        value="delete-competition"
                        className="icon-button delete"
                        title="Ta bort tävling">
                        <span className="material-icons">delete</span>
                    </button>
                </Form>
            </div>
        </div>
    );
}
