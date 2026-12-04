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

export const getEnvironmentColour = (environment: EnvironmentName): string => {
    switch (environment) {
        case 'LOCAL':
            return '#4a4a4a';
        case 'DEV':
            return '#1f6feb';
        case 'TEST':
            return '#b36b00';
        case 'PROD':
            return '#c00000';
    }
};
