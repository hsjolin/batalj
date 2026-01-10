import { Router } from "express";
import { setCache, setError, setGroup } from "../utils";
import {
    createGroup,
    generateUniqueSlug,
    getGroupById,
} from "../db";
import groupRouter from "./group";
import { hashPassword, requireAuth } from "../middleware/auth";
import { PendingGroup } from "../models";

export default function groupsRouter(): Router {
    const router = Router();
    router
        .post("/groups/newSlug", async (req, res, _) => {
            const slug = await generateUniqueSlug(req.body.name);
            if(!slug) {
                setError(req, `Unable to generate unique slug from ${req.body.name}`);
                return;
            } 
            
            const pendingGroup: PendingGroup = {
                name: req.body.name,
                passwordHash: hashPassword(req.body.password),
                slug: slug
            };

            setCache(slug, pendingGroup);
            res.json({ slug });
        })
        .use(requireAuth)
        .post("/groups", async (req, res, _) => {
            const group = await createGroup(req.body);
            if (group && group._id) {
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