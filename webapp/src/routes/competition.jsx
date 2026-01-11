import {
    Outlet,
    Form,
    NavLink,
    redirect,
    useLoaderData,
    useNavigation,
    useParams,
    useRevalidator
} from "react-router-dom";

import { useState, useEffect } from "react";

import {
    getActivities,
    createActivity,
    getContacts,
    getCompetition,
    getGroup,
    deleteCompetition
} from "../api";

import {
    addWebsocketListener,
    removeWebsocketListener
} from "../websocket";

export async function loader({ params }) {
    const [activities, contacts, competition, group] = await Promise.all([
        getActivities(params.groupSlug, params.competitionId),
        getContacts(params.groupSlug),
        getCompetition(params.groupSlug, params.competitionId),
        getGroup(params.groupSlug)
    ]);

    return { activities, contacts, competition, group };
}

export async function action({ request, params }) {
    const formData = await request.formData();
    const intent = formData.get("intent");
    switch (intent) {
        case "create-activity":
            const activity = await createActivity(params);
            return redirect(`activities/${activity._id}/edit`);
        case "delete-competition":
            await deleteCompetition(params.competitionId, params.groupSlug);
            return redirect(`/group/${params.groupSlug}`);
    }
}

export default function Competition() {
    const { activities, competition, group } = useLoaderData();
    const navigation = useNavigation();
    const params = useParams();
    const revalidator = useRevalidator();

    const [showActivities, setShowActivities] = useState(true);
    const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

    useEffect(() => {
        const listenerRef = addWebsocketListener("competition", params.groupSlug,
            async evnt => {
                if (evnt.type === "message" && (
                    evnt.message === "activity" ||
                    evnt.message === "competition")
                ) {
                    revalidator.revalidate();
                }
            }
        );

        return () => {
            removeWebsocketListener(listenerRef);
        };
    }, []);

    return (
        <>
            {/* Mobile hamburger button */}
            <button
                className="mobile-menu-toggle"
                onClick={() => setMobileMenuOpen(!mobileMenuOpen)}
                aria-label="Meny">
                <span className="material-icons">
                    {mobileMenuOpen ? 'close' : 'menu'}
                </span>
            </button>

            <div id="sidebar" className={mobileMenuOpen ? 'mobile-open' : ''}>
                <div id="group-header">
                    <NavLink to={`/group/${params.groupSlug}`} className="back-link">
                        <span className="material-icons">arrow_back</span>
                        {group.name}
                    </NavLink>
                    <NavLink
                        to=""
                        className="competition-title-link"
                        onClick={() => setMobileMenuOpen(false)}>
                        <span className="material-icons">emoji_events</span>
                        {competition.name}
                    </NavLink>
                </div>

                <nav>
                    {/* Activities section */}
                    <div className="menu-section">
                        <button
                            className="menu-section-header"
                            onClick={() => setShowActivities(!showActivities)}>
                            <span className="material-icons">
                                {showActivities ? 'expand_more' : 'chevron_right'}
                            </span>
                            <span>Grenar</span>
                            <span className="badge">{activities.length}</span>
                        </button>
                        {showActivities && (
                            <div className="menu-section-content">
                                <Form method="post">
                                    <ul>
                                        {activities.map(activity => (
                                            <li key={activity._id}>
                                                <NavLink
                                                    to={`activities/${activity._id}`}
                                                    className={({ isActive, isPending }) =>
                                                        isActive
                                                            ? "active"
                                                            : isPending
                                                                ? "pending"
                                                                : ""}
                                                    onClick={() => setMobileMenuOpen(false)}>
                                                    <span className="material-icons">sports_score</span>
                                                    {activity.name || <i>Gren utan namn</i>}
                                                </NavLink>
                                            </li>
                                        ))}
                                        <li>
                                            <button
                                                type="submit"
                                                name="intent"
                                                value="create-activity"
                                                className="text"
                                                onClick={() => setMobileMenuOpen(false)}>
                                                <span className="material-icons">add</span>
                                                Ny gren
                                            </button>
                                        </li>
                                    </ul>
                                </Form>
                            </div>
                        )}
                    </div>
                </nav>
            </div>
            <div
                id="detail"
                className={navigation.state === "loading" ? "loading" : ""}>
                <Outlet />
            </div>
        </>
    );
}
