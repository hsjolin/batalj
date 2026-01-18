import { Router } from "express";
import crypto from "crypto";
import { setCache, setError, setGroup } from "../utils";
import {
    createGroup,
    generateUniqueSlug,
    getGroupById,
} from "../db";
import groupRouter from "./group";
import { hashPassword, requireAuth } from "../middleware/auth";
import { PendingGroup } from "../models";
import { sendInviteEmail, sendNewGroup as sendNewGroupMail } from "../services/email";

export default function groupsRouter(): Router {
    const router = Router();
    router
        .post("/groups/newSlug", async (req, res, _) => {
            if (!verifyInput(req.body)) {
                setError(req, "Bad request");
                return;
            }

            const groupName = req.body.name;
            const groupPassword = req.body.password;
            const email = req.body.mail;
            
            const groupSlug = await generateUniqueSlug(req.body.name);
            if(!groupSlug) {
                setError(req, `Unable to generate unique slug from ${req.body.name}`);
                return;
            } 
            
            const token = crypto.randomBytes(32).toString('hex');

            const pendingGroup: PendingGroup = {
                name: groupName,
                passwordHash: hashPassword(groupPassword),
                slug: groupSlug,
                token: token
            };

            sendNewGroupMail(email, groupName, token, groupPassword, groupSlug);
            setCache(groupSlug, pendingGroup);
            res.json({slug: groupSlug});
        })
        .use(requireAuth)
        .post("/groups", async (req, res, _) => {
            const group = await createGroup(req.body);
            if (group && group._id) {
                sendInviteEmail
                res.json(group);
            }

            setError(req, `Unable to create group ${req.body.name}`);
        })
        .use("/groups/:groupId", async (req, res, next) => {
            const group = await getGroupById(req.params.groupId);
            if (group) {
                setGroup(req, group);
                return groupRouter()(req, res, next);
            }

            setError(req, `Group with id ${req.params.groupId} was not found`);
            next();
        });

    return router;
}

function verifyInput(body: any): boolean {
    const groupName = body?.name;
    const groupPassword = body?.password;
    const email = body?.mail;

    if (!groupName 
        || typeof groupName !== 'string' 
        || groupName.trim().length === 0) {
        return false;
    }

    if (!groupPassword 
        || typeof groupPassword !== 'string' 
        || groupPassword.length < 4) {
        return false;
    }

    if (!email 
        || typeof email !== 'string' 
        || !isValidEmail(email)) {
        return false;
    }

    return true;
}

function isValidEmail(email: string): boolean {
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    return emailRegex.test(email);
}
