import { Request } from "express";
import { Competition, Contact, Event, Activity, Group, PendingGroup } from "../models";

const cache = new Map<string, { data: any, expires: number }>();

setInterval(() => {
    const now = Date.now();
    let deletedCount = 0;

    for (const [key, value] of cache.entries()) {
        if (now > value.expires) {
            cache.delete(key);
            deletedCount++;
        }
    }

    if (deletedCount > 0) {
        console.log(`Cache cleanup: removed ${deletedCount} expired entries`);
    }
}, 1 * 60 * 1000);

export function getCached<T>(key: string): T | null {
    const cached = cache.get(key);
    if (!cached) {
        return null;
    }
    
    return cached.data;
}

export function setCache(key: string, data: any, ttlMinutes: number = 5) {
    cache.set(key, {
        data,
        expires: Date.now() + (ttlMinutes * 60 * 1000)
    });
}

export function getPendingGroupByToken(token: string): PendingGroup | null {
    for (const [_, value] of cache.entries()) {
        const pendingGroup = value.data as PendingGroup;
        if (pendingGroup?.token === token) {
            return pendingGroup;
        }
    }
    return null;
}

export function getGroup(req: Request): Group {
    return get<Group>("Group", req);
}

export function setGroup(req: Request, group: Group): void {
    set("Group", group, req);
}

export function getContact(req: Request): Contact {
    return get<Contact>("Contact", req);
}

export function setContact(req: Request, contact: Contact): void {
    set("Contact", contact, req);
}

export function getCompetition(req: Request): Competition {
    return get<Competition>("Competition", req);
}

export function setCompetition(req: Request, competition: Competition): void {
    set("Competition", competition, req);
}

export function getEvent(req: Request): Event {
    return get<Event>("Event", req);
}

export function setEvent(req: Request, event: Event): void {
    set("Event", event, req);
}

// Activity aliases (new naming convention)
export const getActivity = getEvent;
export const setActivity = setEvent;

// export function getEntityType(req: Request): EntityType {
//     return get<EntityType>("EntityType", req);
// }

// export function setEntityType(req: Request, event: EntityType): void {
//     set("EntityType", event, req);
// }

export function setError(req: Request, message: string): void {
    set("Error", message, req);
}

export function getError(req: any): string | null {
    const value = req["Error"];
    if (value) {
        return value as string;
    }

    return null;
}

function get<T>(name: string, req: any): T {
    const value = req[name];
    if (value) {
        return value as T;
    }

    throw Error(`${name} was null or undefined`);
}

function set(name: string, value: any, req: any): void {
    req[name] = value;
}