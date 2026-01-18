import { Router } from "express";
import { getGroupBySlug, getContacts, getInviteToken, markInviteTokenUsed, createGroup } from "../db";
import { cookieName, verifyPassword } from "../middleware/auth";
import { PendingGroup } from "../models";
import { getPendingGroupByToken } from "../utils";

export default function authRouter(): Router {
    const router = Router();

    // POST /api/v1/auth/login
    router.post("/login", async (req, res) => {
        const { groupSlug, password } = req.body;
        if (!groupSlug || !password) {
            return res.status(400).json({ error: "Group slug and password required" });
        }

        let group = await getGroupBySlug(groupSlug);

        if (!group || !verifyPassword(password, group.password)) {
            return res.status(401).json({ error: "Invalid group ID or password" });
        }

        // Set cookie to first contact as default
        res.cookie(cookieName, group._id!.toString(), {
            httpOnly: true,
            maxAge: 30 * 24 * 60 * 60 * 1000, // 30 days
            sameSite: 'lax'
        });

        res.json({
            success: true,
            groupSlug: group.slug,
            groupId: group._id!.toString()
        });
    });

    // GET /api/v1/auth/verify-token/:token
    router.get("/verify-token/:token", async (req, res) => {
        const { token } = req.params;

        // First, check if this is a pending group activation token
        const pendingGroup = getPendingGroupByToken(token);
        if (pendingGroup) {
            // Create the group from pending data
            const group = await createGroup({
                name: pendingGroup.name,
                slug: pendingGroup.slug,
                password: pendingGroup.passwordHash,
                notes: ""
            });

            if (!group || !group._id) {
                return res.status(500).json({ error: "Could not create group" });
            }

            // Set auth cookie
            res.cookie(cookieName, group._id.toString(), {
                httpOnly: true,
                maxAge: 30 * 24 * 60 * 60 * 1000,
                sameSite: 'lax'
            });

            return res.json({
                success: true,
                groupSlug: group.slug
            });
        }

        // Otherwise, check if it's an invite token for an existing group
        const tokenData = await getInviteToken(token);
        if (!tokenData) {
            return res.status(404).json({ error: "Invalid or expired token" });
        }

        // Mark token as used
        await markInviteTokenUsed(token);

        res.cookie(cookieName, tokenData.group._id!.toString(), {
            httpOnly: true,
            maxAge: 30 * 24 * 60 * 60 * 1000,
            sameSite: 'lax'
        });

        res.json({
            success: true,
            groupSlug: tokenData.group.slug
        });
    });

    // POST /api/v1/auth/logout
    router.post("/logout", (req, res) => {
        res.clearCookie(cookieName);
        res.json({ success: true });
    });

    return router;
}
