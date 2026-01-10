import { Request, Response, NextFunction } from "express";
import { getGroupById } from "../db";
import crypto from "crypto";

export const cookieName = "x-auth-token";
/**
 * Hash a password using SHA256
 */
export function hashPassword(password: string): string {
    return crypto.createHash('sha256').update(password).digest('hex');
}

/**
 * Verify a password against a hash
 */
export function verifyPassword(password: string, hash: string): boolean {
    return hashPassword(password) === hash;
}

/**
 * Middleware to require authentication via groupId cookie
 */
export async function requireAuth(req: Request, res: Response, next: NextFunction) {
    const groupId = req.cookies
        ? req.cookies[cookieName]
        : undefined;

    if (!groupId) {
        return res.status(401).json({ error: "Not authenticated" });
    }

    const group = await getGroupById(groupId);
    if (!group) {
        return res.status(401).json({ error: "Invalid authentication" });
    }

    // Store contact in request context
    (req as any).currentGroup = group;
    next();
}

/**
 * Generate a secure random invite token
 */
export function generateInviteToken(): string {
    return crypto.randomBytes(32).toString('hex');
}
