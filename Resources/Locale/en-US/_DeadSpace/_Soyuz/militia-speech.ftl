militia-speech-locate = { $statement }. { $where }
militia-speech-address = { $recipient }! { $statement }
militia-speech-north = North of me
militia-speech-south = South of me
militia-speech-east = East of me
militia-speech-west = West of me
militia-speech-nearby = Right by me
militia-speech-to-patient = to the casualty
militia-speech-toward-you = to you

militia-speech-ack =
    { $variant ->
       *[0] I hear you. { $statement }
        [1] Copy. { $statement }
        [2] I'm here. { $statement }
        [3] Got you. { $statement }
    }

militia-speech-contact =
    { $variant ->
       *[0] I see a hostile
        [1] Contact
        [2] Our guests just showed up
        [3] Heads up, I've got eyes on someone
        [4] Death to the USSP! Hostile in sight
    }

militia-speech-lost-contact =
    { $variant ->
       *[0] Lost sight of the target
        [1] Can't see them anymore. Last position
        [2] Lost them. Watch where they just were
        [3] They're out of sight. That's where I saw them last
    }

militia-speech-grenade =
    { $variant ->
       *[0] Grenade, look out
        [1] Grenade! Get down
        [2] Grenade! Scatter
        [3] Watch it, grenade
    }

militia-speech-under-fire =
    { $variant ->
       *[0] They're shooting at me
        [1] Taking fire
        [2] Damn, they're on me
        [3] Incoming on my position
    }

militia-speech-through-glass =
    { $variant ->
       *[0] They're shooting through the glass
        [1] That glass won't stop their shots
        [2] Damn, it's coming right through the glass
        [3] I'm taking fire through the glass
    }

militia-speech-blocked-sector =
    { $variant ->
       *[0] Can't hit them from here
        [1] Shot's blocked from this position
        [2] Figures. I can't get a shot through
        [3] I've got eyes but no shot
        [4] That physicist would have a crowbar for this. I've got no shot from here
    }

militia-speech-reloading =
    { $variant ->
       *[0] Changing mags
        [1] Hold on, reloading
        [2] Give me a second to swap mags
        [3] Keep your eyes open. I'm reloading
        [4] Where's a chainsaw when you need one? Hang on, swapping mags
    }

militia-speech-reloaded =
    { $variant ->
       *[0] Ready
        [1] Fresh mag in
        [2] All right, I can shoot again
        [3] Reloaded. I'm with you
        [4] Fresh mag in. The Legion's still in this fight
    }

militia-speech-covering =
    { $variant ->
       *[0] I've got you covered
        [1] I'm holding the sector. Change mags
        [2] Take your time. I'm watching
        [3] Go ahead, I've got this sector
        [4] Go ahead and reload. Sandwich later, I've got you now
    }

militia-speech-retreating =
    { $variant ->
       *[0] Moving to cover
        [1] Changing position. Falling back
        [2] It's getting hot here. I'm pulling back
        [3] I'm backing off to cover
        [4] Falling back. The Legion still needs me
    }

militia-speech-wounded =
    { $variant ->
       *[0] I'm hit. Need a medic
        [1] Doc, I need a hand
        [2] They got me. Can you take a look?
        [3] Doc, can you come over? I'm hit
        [4] Doc, I'm hit. Do you take bottle caps?
    }

militia-speech-approaching =
    { $variant ->
       *[0] I'm coming { $toward }
        [1] Moving { $toward }
        [2] I'm running { $toward } now
        [3] I'll get { $toward } in a second
    }

militia-speech-treating =
    { $variant ->
       *[0] Starting treatment
        [1] I'm working on the wound
        [2] Hang in there. I've got the wound
        [3] Give me a second. I'm treating it
        [4] I could use some medi-gel right now. Hang in there, I've started
    }

militia-speech-treated =
    { $variant ->
       *[0] That should do it
        [1] I'm done with this wound
        [2] There, that part's sorted
        [3] All done. Hang in there
    }

militia-speech-no-path =
    { $variant ->
       *[0] I can't get { $toward }
        [1] No way through { $toward }
        [2] Damn, the way { $toward } is blocked
        [3] I can't get { $toward } from here
        [4] I could use a portal gun. I can't get { $toward }
    }
