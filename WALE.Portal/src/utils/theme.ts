export type Theme = 'classic' | 'govuk' | 'moj';

export const themes: Theme[] = ['classic', 'govuk', 'moj'];

const storageKey = 'wale-theme';

export const themeLabels: Record<Theme, string> = {
    classic: 'Classic',
    govuk: 'GOV.UK',
    moj: 'MOJ'
};

export function getStoredTheme(): Theme {
    try {
        const stored = localStorage.getItem(storageKey) as Theme | null;

        return stored && themes.includes(stored) ? stored : 'classic';
    } catch {
        return 'classic';
    }
}

export function applyTheme(theme: Theme): void {
    document.documentElement.setAttribute('data-theme', theme);

    try {
        localStorage.setItem(storageKey, theme);
    } catch {
        // Storage throws in a private window; the theme still applies to this page.
    }
}

export type ColourScheme = 'light' | 'dark';

const schemes: ColourScheme[] = ['light', 'dark'];

const schemeKey = 'wale-colour-scheme';

export const schemeLabels: Record<ColourScheme, string> = {
    light: 'Light',
    dark: 'Dark'
};

export function getStoredScheme(): ColourScheme {
    try {
        const stored = localStorage.getItem(schemeKey) as ColourScheme | null;

        if (stored && schemes.includes(stored)) {
            return stored;
        }
    } catch {
        // Falls through to the operating system's preference.
    }

    return window.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
}

export function nextScheme(scheme: ColourScheme): ColourScheme {
    return scheme === 'dark' ? 'light' : 'dark';
}

export function applyScheme(scheme: ColourScheme): void {
    document.documentElement.setAttribute('data-scheme', scheme);

    try {
        localStorage.setItem(schemeKey, scheme);
    } catch {
        // Storage throws in a private window; the scheme still applies to this page.
    }
}
