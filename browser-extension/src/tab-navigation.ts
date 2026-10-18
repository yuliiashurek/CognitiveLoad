export interface TargetTabState {
    activated: boolean;
    stopping: boolean;
    sealed: boolean;
    targetTabId?: number;
    targetOrigin: string;
}

export interface CandidateTab {
    id?: number;
    openerTabId?: number;
    active?: boolean;
    url?: string;
}

export function sameOriginActiveSuccessorTabId(state: TargetTabState, candidate: CandidateTab): number | null {
    if (!state.activated || state.stopping || state.sealed || state.targetTabId === undefined
        || candidate.id === undefined || candidate.id === state.targetTabId
        || candidate.active !== true || !candidate.url) {
        return null;
    }

    try {
        return new URL(candidate.url).origin === state.targetOrigin ? candidate.id : null;
    } catch {
        return null;
    }
}
