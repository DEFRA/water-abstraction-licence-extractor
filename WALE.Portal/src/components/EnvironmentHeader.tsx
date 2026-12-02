import {useEffect, useState} from 'react';
import {Link, useLocation, useSearchParams} from 'react-router-dom';
import {waleApiBaseUrl} from '../api/apiClient.ts';
import {getProcessRuns} from '../utils/dropDownUtils.tsx';
import {processNotificationService} from '../utils/processNotificationService.ts';
import {getEnvironmentColour, getEnvironmentName} from '../utils/environment.ts';
import {
    applyScheme,
    applyTheme,
    getStoredScheme,
    getStoredTheme,
    nextScheme,
    schemeLabels,
    themeLabels,
    themes,
    type ColourScheme,
    type Theme
} from '../utils/theme.ts';

export function EnvironmentHeader() {
    const [searchParams] = useSearchParams();
    const location = useLocation();
    const [runLabel, setRunLabel] = useState<string | null>(null);
    const [isConnected, setIsConnected] = useState(processNotificationService.isConnected);
    const [theme, setTheme] = useState<Theme>(getStoredTheme);
    const [scheme, setScheme] = useState<ColourScheme>(getStoredScheme);

    const chooseTheme = (next: Theme) => {
        setTheme(next);
        applyTheme(next);
    };

    const switchScheme = () => {
        const next = nextScheme(scheme);

        setScheme(next);
        applyScheme(next);
    };

    const processRunId = Number(searchParams.get('processRunId')) || null;
    const environment = getEnvironmentName(waleApiBaseUrl);
    const colour = getEnvironmentColour(environment);

    useEffect(() => {
        if (!processRunId) {
            setRunLabel(null);
            return;
        }

        let cancelled = false;

        getProcessRuns()
            .then(runs => {
                if (cancelled) return;

                const run = runs.find(r => r.processRunId === processRunId);

                setRunLabel(run?.name && run?.description
                    ? `${run.name} (${run.description})`
                    : run?.name || run?.description || null);
            })
            .catch(error => {
                console.warn('Could not load the process run name', error);
                if (!cancelled) setRunLabel(null);
            });

        return () => {
            cancelled = true;
        };
    }, [processRunId]);

    useEffect(() => {
        let disposed = false;

        const setState = () => {
            if (!disposed) setIsConnected(processNotificationService.isConnected);
        };

        const unsubscribeReconnecting = processNotificationService.onReconnecting(setState);
        const unsubscribeReconnected = processNotificationService.onReconnected(setState);
        const unsubscribeClosed = processNotificationService.onClosed(setState);

        void processNotificationService.start().then(setState).catch(error => {
            console.error('SignalR connection error:', error);
            setState();
        });

        return () => {
            disposed = true;
            unsubscribeReconnecting();
            unsubscribeReconnected();
            unsubscribeClosed();
        };
    }, []);

    return (
        <div
            style={{
                background: colour,
                color: '#fff',
                padding: '10px 16px',
                display: 'flex',
                alignItems: 'baseline',
                gap: '18px',
                fontSize: '26px',
                lineHeight: 1.2,
                letterSpacing: '0.5px',
                position: 'sticky',
                top: 0,
                zIndex: 1000
            }}
        >
            <div style={{flex: 1, display: 'flex', alignItems: 'baseline', gap: '18px'}}>
                {location.pathname !== '/' && (
                    <Link
                        to="/"
                        title="Back to process runs"
                        style={{color: '#fff', textDecoration: 'none'}}
                    >
                        &#8617;
                    </Link>
                )}

                <span style={{fontWeight: 800}}>{environment}</span>
            </div>

            {processRunId && (
                <div
                    style={{
                        fontWeight: 600,
                        minWidth: 0,
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap'
                    }}
                >
                    Run {processRunId}{runLabel ? ` - ${runLabel}` : ''}
                </div>
            )}

            <div
                style={{
                    flex: 1,
                    display: 'flex',
                    justifyContent: 'flex-end',
                    alignItems: 'baseline',
                    gap: '14px',
                    fontSize: '18px'
                }}
            >
                <span style={{opacity: 0.9, whiteSpace: 'nowrap'}}>
                    SignalR: {isConnected ? 'Connected' : 'Disconnected'}
                </span>

                {/* Both controls are styled inline so the styling they switch cannot restyle
                    them out of legibility. */}
                <select
                    value={theme}
                    onChange={(e) => chooseTheme(e.target.value as Theme)}
                    title="Styling"
                    style={{
                        font: 'inherit',
                        /* liststyles.css sets select { width: 100% } for the filter row. */
                        width: 'auto',
                        padding: '2px 6px',
                        color: '#fff',
                        background: 'rgba(255, 255, 255, 0.18)',
                        border: '1px solid rgba(255, 255, 255, 0.6)',
                        borderRadius: '3px',
                        cursor: 'pointer'
                    }}
                >
                    {themes.map(option => (
                        <option key={option} value={option} style={{color: '#000'}}>
                            {themeLabels[option]}
                        </option>
                    ))}
                </select>

                <button
                    type="button"
                    onClick={switchScheme}
                    title={`Switch to ${schemeLabels[nextScheme(scheme)].toLowerCase()}`}
                    style={{
                        font: 'inherit',
                        padding: '2px 10px',
                        color: '#fff',
                        background: 'rgba(255, 255, 255, 0.18)',
                        border: '1px solid rgba(255, 255, 255, 0.6)',
                        borderRadius: '3px',
                        boxShadow: 'none',
                        cursor: 'pointer'
                    }}
                >
                    {schemeLabels[nextScheme(scheme)]}
                </button>
            </div>
        </div>
    );
}
