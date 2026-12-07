interface VarTagProps {
    parentAggregateId?: string;
}

// Marks an aggregate that is a variation nested in another licence's aggregate
export function VarTag({parentAggregateId}: VarTagProps) {
    if (!parentAggregateId) {
        return null;
    }

    return (
        <span title={`Variation of ${parentAggregateId}`} style={{
            backgroundColor: "teal",
            color: "white",
            fontSize: "0.7em",
            padding: "2px 5px",
            borderRadius: "3px",
            marginLeft: "2px",
            verticalAlign: "middle",
            fontWeight: "bold",
            fontFamily: "sans-serif"
        }}>Var</span>
    );
}
