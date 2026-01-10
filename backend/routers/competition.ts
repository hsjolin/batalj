import { Router } from "express";
import { getCompetition } from "../utils";
import {
    deleteCompetition,
    updateCompetition,
    getCompetitionStatistics
} from "../db";
import eventsRouter from "./events";
import { requireAuth } from "../middleware/auth";

export default function competitionRouter(): Router {
    const router = Router();
    router
        .use(requireAuth)
        .get("/", (req, res, _) => {
            const competition = getCompetition(req);
            res.json(competition);
        })
        .put("/", async (req, res, _) => {
            const result = await updateCompetition(getCompetition(req)._id!.toString(), req.body);
            res.json(result);
        })
        .delete("/", async (req, res, _) => {
            const result = await deleteCompetition(getCompetition(req)._id!.toString());
            res.json(result);
        })
        .get("/statistics", async (req, res, _) => {
            const competition = getCompetition(req);
            const stats = await getCompetitionStatistics(competition._id!.toString());
            res.json(stats);
        })
        .use("/events", eventsRouter())
        .use("/activities", eventsRouter()); // Support both paths for backward compatibility

    return router;
}