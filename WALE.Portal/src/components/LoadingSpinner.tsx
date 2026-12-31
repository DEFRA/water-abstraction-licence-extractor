import '../assets/loadingspinner.css'

interface LoadingSpinnerProps {
    text: string;
}

export function LoadingSpinner({text}: LoadingSpinnerProps) {
    return (
        <div className="loading-spinner" role="status">
            <div className="loading-spinner-ring" aria-hidden="true"/>
            <p>{text}</p>
        </div>
    );
}

export default LoadingSpinner;
