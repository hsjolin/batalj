import {
    Form,
    redirect,
    useLoaderData
} from "react-router-dom";

import {
    getContact,
    deleteContact
} from "../api";

export async function loader({ params }) {

    const contact = await getContact(params.groupSlug, params.contactId);

    if (contact) {
        document.title = `${window.documentTitle}: ${contact.first} ${contact.last}`;
        return { contact };
    }

    throw new Response("", {
        status: 404,
        statusText: "Kontakten hittades inte"
    });
}

export async function action({ params }) {
    await deleteContact(params.contactId, params.groupSlug);
    return redirect(`/group/${params.groupSlug}/`);
}

export default function Contact() {
    const { contact } = useLoaderData();

    return (
        <div id="contact">
            <div>
                <img
                    key={contact.avatar}
                    src={contact.avatar ||
                        `https://robohash.org/${contact._id}.png?size=200x200`
                    }
                />
            </div>

            <div>
                <h1>
                    {contact.first || contact.last ? (
                        <>
                            {contact.first} {contact.last}
                        </>
                    ) : (
                        <i>Kontakt utan namn</i>
                    )}{" "}
                </h1>

                {contact.notes && <p>{contact.notes}</p>}

                <div className="page-actions">
                    <Form action="edit">
                        <button type="submit" className="icon-button" aria-label="Redigera">
                            <span className="material-icons">edit</span>
                        </button>
                    </Form>
                    <Form
                        method="post"
                        onSubmit={(event) => {
                            if (!confirm("Vill du verkligen ta bort denna kontakt?")) {
                                event.preventDefault();
                            }
                        }}
                    >
                        <button type="submit" name="delete-intent" className="icon-button delete" aria-label="Ta bort">
                            <span className="material-icons">delete</span>
                        </button>
                    </Form>
                </div>
            </div>
        </div>
    );
}