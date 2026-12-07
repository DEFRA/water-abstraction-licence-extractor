export type EnvironmentName = 'LOCAL' | 'DEV' | 'TEST' | 'PROD';

// Derived from the API host because DockerStart.sh injects WALE_API_BASE_URL and nothing
// else. An explicit WALE_ENVIRONMENT would make this a lookup rather than a guess.
export const getEnvironmentName = (apiBaseUrl?: string): EnvironmentName => {
    if (!apiBaseUrl) {
        return 'LOCAL';
    }

    const host = apiBaseUrl.replace(/^https?:\/\//, '').split('/')[0].toLowerCase();

    if (host.startsWith('localhost') || host.startsWith('127.0.0.1') || host.startsWith('[::1]')) {
        return 'LOCAL';
    }

    if (/(^|[-.])dev([-.]|$)/.test(host)) {
        return 'DEV';
    }

    if (/(^|[-.])(tst|test|qa|sandbox)([-.]|$)/.test(host)) {
        return 'TEST';
    }

    return 'PROD';
};

// Carried as the header tag's background behind white 13px bold text, so each has to clear
// 4.5:1. The original TEST amber (#b36b00) sat at 4.18 and the DEV blue (#1f6feb) at 4.63.
export const getEnvironmentColour = (environment: EnvironmentName): string => {
    switch (environment) {
        case 'LOCAL':
            return '#4a4a4a';
        case 'DEV':
            return '#1a5fd0';
        case 'TEST':
            return '#9c5d00';
        case 'PROD':
            return '#c00000';
    }
};
