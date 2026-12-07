import {Aggregate, AggregateDifferenceReason, AggregateVariation} from "../api/generated/apiClient.ts";

export interface FlattenedAggregateRow {
    aggregate: Aggregate;
    // Set when the row is a variation nested in an incoming (other source licence) aggregate
    parent?: Aggregate;
    variationReasons?: AggregateDifferenceReason[];
    percentageSimilarity?: number;
}

/**
 * Top-level aggregates, followed by a row for each variation that belongs to `licenceNumber` but is nested in an
 * aggregate from a different source licence. Those variations are this licence's own aggregates (so are shown and
 * verified as outgoing); a variation whose Id is already a top-level aggregate isn't repeated.
 */
export function flattenWithVariations(aggregates: Aggregate[] | undefined, licenceNumber: string | undefined): FlattenedAggregateRow[] {
    const topLevel = aggregates ?? [];
    const topLevelIds = new Set(topLevel.map(a => a.id).filter(id => !!id));
    const rows: FlattenedAggregateRow[] = topLevel.map(aggregate => ({aggregate}));

    if (!licenceNumber) {
        return rows;
    }

    for (const parent of topLevel) {
        if (!parent.sourceLicenceNumber || parent.sourceLicenceNumber === licenceNumber) {
            continue;
        }

        for (const variation of (parent.variations ?? []) as AggregateVariation[]) {
            if (variation.sourceLicenceNumber !== licenceNumber || (variation.id && topLevelIds.has(variation.id))) {
                continue;
            }

            rows.push({
                aggregate: Aggregate.fromJS(variation),
                parent,
                variationReasons: variation.variationReasons,
                percentageSimilarity: variation.percentageSimilarity
            });
        }
    }

    return rows;
}

/** Ids of the incoming aggregates that have at least one variation row; these aren't shown as incoming. */
export function getVariationParentIds(rows: Pick<FlattenedAggregateRow, 'parent'>[]): Set<string> {
    return new Set(rows
        .map(r => r.parent?.id)
        .filter((id): id is string => !!id));
}

/** The aggregate as posted in verification JSON: a variation row carries its parent's Id and its variation info. */
export function toVerificationValue(aggregate: Aggregate, info: Omit<FlattenedAggregateRow, 'aggregate'> | undefined): Aggregate | AggregateVariation {
    if (!info?.parent?.id) {
        return aggregate;
    }

    return AggregateVariation.fromJS({
        ...aggregate.toJSON(),
        parentAggregateId: info.parent.id,
        variationReasons: info.variationReasons?.map(r => r.toJSON()),
        percentageSimilarity: info.percentageSimilarity
    });
}
