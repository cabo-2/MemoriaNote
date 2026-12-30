# Run inside zsh -f -i before starting the visible recording.
fpath=("$MN_DEMO_FUNCTIONS" $fpath)
autoload -Uz compinit
compinit -u -D || return 1
bindkey -e
bindkey '^I' expand-or-complete
setopt autolist
unsetopt beep listbeep automenu menucomplete listambiguous
zstyle ':completion:*' group-name ''
zstyle ':completion:*:descriptions' format '%F{cyan}%d%f'
PROMPT='%F{cyan}lantern%f %% '
RPROMPT=''
PROMPT_EOL_MARK=''
print -r -- 'MN_DEMO_READY'
