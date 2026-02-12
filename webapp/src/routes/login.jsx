import { useState, useEffect } from "react";
import { Form, redirect, useNavigate, useSearchParams, useActionData } from "react-router-dom";
import { login, verifyToken, createUniqueSlug } from "../api";

export async function action({ request }) {
    const formData = await request.formData();
    const intent = formData.get("intent");
    const groupSlug = formData.get("groupSlug");
    const password = formData.get("password");

    if (intent === "create-group") {
        const groupName = formData.get("groupName");
        const mail = formData.get("mail");
        try {
            await createUniqueSlug({
                name: groupName,
                password: password,
                mail: mail
            });

            return { groupCreated: true, email: mail };
        } catch (error) {
            return { error: "Kunde inte skapa grupp" };
        }
    }

    try {
        await login(groupSlug, password);
        return redirect(`/group/${groupSlug}`);
    } catch (error) {
        return { error: "Ogiltigt grupp-ID eller lösenord" };
    }
}

export default function Login() {
    const navigate = useNavigate();
    const [searchParams] = useSearchParams();
    const actionData = useActionData();
    const [error, setError] = useState(null);
    const [verifying, setVerifying] = useState(false);
    const [showCreateGroup, setShowCreateGroup] = useState(false);

    useEffect(() => {
        const token = searchParams.get("token");
        if (token) {
            setVerifying(true);
            verifyToken(token)
                .then(result => {
                    navigate(`/group/${result.groupSlug}`);
                })
                .catch(err => {
                    setError("Ogiltig eller utgången inbjudningslänk");
                    setVerifying(false);
                });
        }
    }, [searchParams, navigate]);

    const brandPanel = (
        <div className="login-brand">
            <span className="material-icons login-brand-icon">emoji_events</span>
            <h1>Batalj</h1>
            <p>Skapa tävlingar, registrera resultat och följ ställningen i realtid.</p>
        </div>
    );

    if (verifying) {
        return (
            <div id="login">
                {brandPanel}
                <div className="login-card">
                    <div className="login-header">
                        <span className="material-icons login-icon">emoji_events</span>
                        <h1>Batalj</h1>
                    </div>
                    <p>Verifierar inbjudan...</p>
                </div>
            </div>
        );
    }

    if (actionData?.groupCreated) {
        return (
            <div id="login">
                {brandPanel}
                <div className="login-card">
                    <div className="login-header">
                        <span className="material-icons login-icon">emoji_events</span>
                        <h1>Batalj</h1>
                    </div>
                    <div className="login-success">
                        <span className="material-icons">mark_email_read</span>
                        <h2>Aktiveringsmail skickat!</h2>
                    </div>
                    <p>
                        Vi har skickat ett mail till <strong>{actionData.email}</strong> med en länk för att aktivera din grupp.
                    </p>
                    <p>
                        Kolla din inkorg (och skräpposten) och klicka på länken i mailet för att komma igång.
                    </p>
                    <button type="button" onClick={() => window.location.reload()}>
                        Tillbaka till inloggning
                    </button>
                </div>
            </div>
        );
    }

    return (
        <div id="login">
            {brandPanel}
            <div className="login-card">
                <div className="login-header">
                    <span className="material-icons login-icon">emoji_events</span>
                    <h1>Batalj</h1>
                </div>

                {!showCreateGroup ? (
                    <>
                        <h2>Logga in</h2>
                        <Form method="post">
                            <div>
                                <label htmlFor="groupSlug">Grupp-ID</label>
                                <input
                                    type="text"
                                    id="groupSlug"
                                    name="groupSlug"
                                    required
                                    placeholder="t.ex. familjekampen1256"
                                />
                            </div>
                            <div>
                                <label htmlFor="password">Lösenord</label>
                                <input
                                    type="password"
                                    id="password"
                                    name="password"
                                    required
                                />
                            </div>
                            {(error || actionData?.error) && <p className="error">{error || actionData.error}</p>}
                            <button type="submit" name="intent" value="login">Logga in</button>
                        </Form>
                        <div className="login-footer">
                            <button type="button" className="text" onClick={() => setShowCreateGroup(true)}>
                                Skapa ny grupp
                            </button>
                        </div>
                    </>
                ) : (
                    <>
                        <h2>Skapa ny grupp</h2>
                        <Form method="post">
                            <div>
                                <label htmlFor="groupName">Gruppnamn</label>
                                <input
                                    type="text"
                                    id="groupName"
                                    name="groupName"
                                    required
                                    placeholder="t.ex. Brödrakampen 2026"
                                />
                            </div>
                            <div>
                                <label htmlFor="mail">E-post</label>
                                <input
                                    type="email"
                                    id="mail"
                                    name="mail"
                                    required
                                    placeholder="din@email.se"
                                />
                            </div>
                            <div>
                                <label htmlFor="password">Lösenord</label>
                                <input
                                    type="password"
                                    id="password"
                                    name="password"
                                    required
                                    placeholder="Välj ett lösenord"
                                />
                            </div>
                            {(error || actionData?.error) && <p className="error">{error || actionData.error}</p>}
                            <button type="submit" name="intent" value="create-group">Skapa grupp</button>
                        </Form>
                        <div className="login-footer">
                            <button type="button" className="text" onClick={() => setShowCreateGroup(false)}>
                                Tillbaka till inloggning
                            </button>
                        </div>
                    </>
                )}
            </div>
        </div>
    );
}
