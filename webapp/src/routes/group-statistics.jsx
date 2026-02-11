import { useLoaderData, useParams, useRevalidator } from "react-router-dom";
import { useEffect } from "react";
import { getGroupStatistics, getGroup } from "../api";
import { addWebsocketListener, removeWebsocketListener } from "../websocket";
import { motion, AnimatePresence } from "framer-motion";

export async function loader({ params }) {
    const [statistics, group] = await Promise.all([
        getGroupStatistics(params.groupSlug),
        getGroup(params.groupSlug)
    ]);
    return { statistics, group };
}

export default function GroupStatistics() {
    const { statistics, group } = useLoaderData();
    const params = useParams();
    const revalidator = useRevalidator();

    useEffect(() => {
        const listenerRef = addWebsocketListener("group-statistics", params.groupSlug,
            evnt => {
                if (evnt.message === "score") {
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
        return null;
    };

    return (
        <div id="statistics">
            <div className="statistics-header">
                <span className="material-icons statistics-icon">emoji_events</span>
                <h1>{group.name}</h1>
            </div>

            {sortedStats.length > 0 ? (
                <div className="leaderboard">
                    <table className="statistics-table">
                        <thead>
                            <tr>
                                <th className="placement-col">Placering</th>
                                <th className="name-col">Namn</th>
                                <th className="points-col">Totala poäng</th>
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
            ) : (
                <div className="empty-state">
                    <span className="material-icons">emoji_events</span>
                    <p>Ingen statistik tillgänglig än.</p>
                </div>
            )}
        </div>
    );
}
