"use strict";

function talkSitePattern(url) {
    const origin = /^https:\/\/(?:[a-z0-9-]+\.)*ktalk\.ru\//.exec(url)?.[0];
    return origin ? origin + "*" : undefined;
}
