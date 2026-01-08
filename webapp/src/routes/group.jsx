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

import {
    addWebsocketListener,
    removeWebsocketListener
} from "../websocket";

import { useEffect, useState } from "react";

import {
    createCompetition,
    createContact,
    getGroup,
    getContacts,
    getCompetitions,
    switchContact,
    sendInvite,
    getCurrentUser
} from "../api";

export async function loader({ request, params }) {

    // Fetch directly from API to ensure fresh data
    const [group, currentUser, contacts, competitions] = await Promise.all([
        getGroup(params.groupSlug),
        getCurrentUser(),
        getContacts(params.groupSlug),
        getCompetitions(params.groupSlug)
    ]);
    
    return { contacts, competitions, group, currentUser };
}

export async function action(q) {
    const request = q.request;
    const params = q.params;

    const formData = await request.formData();
    const intent = formData.get("intent");
    switch (intent) {
        case "create-contact":
            const contact = await createContact(params.groupSlug);
            return redirect(`contacts/${contact._id}/edit`);
        case "create-competition":
            const competition = await createCompetition(params.groupSlug);
            return redirect(`competitions/${competition._id}/edit`);
        case "switch-contact":
            const contactId = formData.get("contactId");
            await switchContact(contactId);
            return redirect(`/group/${params.groupSlug}`);
        case "send-invite":
            const email = formData.get("email");
            await sendInvite(params.groupSlug, email);
            return { inviteSent: true };
    }
}

export default function Group() {
    const navigation = useNavigation();
    const params = useParams();

    const { contacts, competitions, group, currentUser } = useLoaderData();

    const [showInviteModal, setShowInviteModal] = useState(false);
    const [inviteEmail, setInviteEmail] = useState("");
    const [inviteSent, setInviteSent] = useState(false);
    const [showCompetitions, setShowCompetitions] = useState(true);
    const [showContacts, setShowContacts] = useState(false);
    const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

    const revalidator = useRevalidator();
    useEffect(() => {
        const listenerRef = addWebsocketListener("group", params.groupSlug,
            async evnt => {
                if (evnt.type === "message" && (
                    evnt.message === "contact" ||
                    evnt.message === "competition")
                ) {
                    revalidator.revalidate();
                }
            }
        );

        // return () => {
        //     removeWebsocketListener(listenerRef);
        // };
    }, []);

    const handleInvite = async (e) => {
        e.preventDefault();
        try {
            await sendInvite(params.groupSlug, inviteEmail);
            setInviteSent(true);
            setTimeout(() => {
                setShowInviteModal(false);
                setInviteEmail("");
                setInviteSent(false);
            }, 2000);
        } catch (error) {
            alert("Kunde inte skicka inbjudan");
        }
    };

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
                    <div id="user-controls">
                        <select
                            value={currentUser?.contactId || ""}
                            onChange={(e) => {
                                const form = new FormData();
                                form.append("intent", "switch-contact");
                                form.append("contactId", e.target.value);
                                fetch(window.location.pathname, {
                                    method: "POST",
                                    body: form,
                                    credentials: "include"
                                }).then(() => revalidator.revalidate());
                            }}>
                            {contacts.map(contact => (
                                <option key={contact._id} value={contact._id}>
                                    {contact.first && contact.last
                                        ? `${contact.first} ${contact.last}`
                                        : contact.first || contact.last || "Namnlös"}
                                </option>
                            ))}
                        </select>
                    </div>
                </div>

                {showInviteModal && (
                    <div className="modal" onClick={() => setShowInviteModal(false)}>
                        <div className="modal-content card" onClick={(e) => e.stopPropagation()}>
                            <h3>Bjud in via e-post</h3>
                            {inviteSent ? (
                                <p>Inbjudan skickad!</p>
                            ) : (
                                <form onSubmit={handleInvite}>
                                    <input
                                        type="email"
                                        placeholder="E-postadress"
                                        value={inviteEmail}
                                        onChange={(e) => setInviteEmail(e.target.value)}
                                        required
                                    />
                                    <div className="button-group">
                                        <button type="submit">Skicka</button>
                                        <button type="button" className="outlined" onClick={() => setShowInviteModal(false)}>Avbryt</button>
                                    </div>
                                </form>
                            )}
                        </div>
                    </div>
                )}

                <nav>
                    {/* Competitions section */}
                    <div className="menu-section">
                        <button
                            className="menu-section-header"
                            onClick={() => setShowCompetitions(!showCompetitions)}>
                            <span className="material-icons">
                                {showCompetitions ? 'expand_more' : 'chevron_right'}
                            </span>
                            <span>Tävlingar</span>
                            <span className="badge">{competitions.length}</span>
                        </button>
                        {showCompetitions && (
                            <div className="menu-section-content">
                                <Form method="post">
                                    <ul>
                                        {competitions.map(competition => (
                                            <li key={competition._id}>
                                                <NavLink
                                                    to={`competitions/${competition._id}`}
                                                    className={({ isActive, isPending }) =>
                                                        isActive
                                                            ? "active"
                                                            : isPending
                                                                ? "pending"
                                                                : ""}
                                                    onClick={() => setMobileMenuOpen(false)}>
                                                    <span className="material-icons">emoji_events</span>
                                                    {competition.name || <i>Tävling utan namn</i>}
                                                </NavLink>
                                            </li>
                                        ))}
                                        <li>
                                            <button
                                                type="submit"
                                                name="intent"
                                                value="create-competition"
                                                className="text"
                                                onClick={() => setMobileMenuOpen(false)}>
                                                <span className="material-icons">add</span>
                                                Ny tävling
                                            </button>
                                        </li>
                                    </ul>
                                </Form>
                            </div>
                        )}
                    </div>

                    {/* Contacts section */}
                    <div className="menu-section">
                        <button
                            className="menu-section-header"
                            onClick={() => setShowContacts(!showContacts)}>
                            <span className="material-icons">
                                {showContacts ? 'expand_more' : 'chevron_right'}
                            </span>
                            <span>Kontakter</span>
                            <span className="badge">{contacts.length}</span>
                        </button>
                        {showContacts && (
                            <div className="menu-section-content">
                                {contacts.length ? (
                                    <ul>
                                        {contacts.map(contact => (
                                            <li key={contact._id}>
                                                <NavLink
                                                    to={`contacts/${contact._id}`}
                                                    className={({ isActive, isPending }) =>
                                                        isActive
                                                            ? "active"
                                                            : isPending
                                                                ? "pending"
                                                                : ""}
                                                    onClick={() => setMobileMenuOpen(false)}>
                                                    <span className="material-icons">person</span>
                                                    {contact.first && contact.last
                                                        ? `${contact.first} ${contact.last}`
                                                        : contact.first || contact.last || <i>Kontakt utan namn</i>}
                                                </NavLink>
                                            </li>
                                        ))}
                                        <li>
                                            <Form method="post">
                                                <button
                                                    type="submit"
                                                    name="intent"
                                                    value="create-contact"
                                                    className="text"
                                                    onClick={() => setMobileMenuOpen(false)}>
                                                    <span className="material-icons">add</span>
                                                    Ny kontakt
                                                </button>
                                            </Form>
                                        </li>
                                        <li>
                                            <button className="text" onClick={() => setShowInviteModal(true)}>
                                                <span className="material-icons">mail</span>
                                                Bjud in
                                            </button>
                                        </li>
                                    </ul>
                                ) : (
                                    <p className="empty-state">Inga kontakter</p>
                                )}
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