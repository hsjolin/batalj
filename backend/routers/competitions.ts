import { Router } from "express";
import { getGroup, setCompetition, setError } from "../utils";
import {
    createCompetition,
    getCompetitionById,
    getCompetitions,
} from "../db";
import competitionRouter from "./competition";
import { requireAuth } from "../middleware/auth";


export default function competitionsRouter(): Router {
    const router = Router();
    router
        .use(requireAuth)
        .get("/", async (req, res, _) => {
            const competitions = await getCompetitions(getGroup(req)._id?.toString()!);
            res.json(competitions);
        })
        .post("/", async (req, res, _) => {
            const competition = await createCompetition({
                groupId: getGroup(req)._id,
                ...req.body
            });

            res.json(competition);
        })
        .use("/:competitionId", async (req, res, next) => {
            const competition = await getCompetitionById(req.params.competitionId);
            const group = getGroup(req);
            if (competition && competition.groupId.equals(group._id)) {
                setCompetition(req, competition);
                return competitionRouter()(req, res, next);
            }

            setError(req, `Competition with id ${req.params.competitionId} was not found`);
            next();
        });

    return router;
}