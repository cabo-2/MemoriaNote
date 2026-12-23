emulate -L zsh
setopt noaliases

if (( $# < 2 )); then
  print -u2 -- 'zsh completion performance driver requires CURRENT and words.'
  exit 2
fi
if [[ -z ${MN_PERF_COMPLETION_SCRIPT:-} ]]; then
  print -u2 -- 'MN_PERF_COMPLETION_SCRIPT is required.'
  exit 2
fi

fpath=("${MN_PERF_COMPLETION_SCRIPT:h}" $fpath)
autoload -Uz _mn

local current=$1
shift
local command_name=use
local token
for token in "$@"; do
  case $token in
    use|ls|cat)
      command_name=$token
      break
      ;;
  esac
done

_arguments() {
  case ${funcstack[2]} in
    _mn)
      state=arguments
      line=($command_name)
      ;;
    _mn_use|_mn_ls|_mn_cat)
      state=mn_dynamic
      ;;
  esac
}

_describe() {
  return 0
}

local -i candidate_count=0
compadd() {
  local display_name
  local -a values displays
  while (( $# )); do
    case $1 in
      -d)
        display_name=$2
        shift 2
        ;;
      -V|-X|-S)
        shift 2
        ;;
      --)
        shift
        values=("$@")
        break
        ;;
      *)
        shift
        ;;
    esac
  done
  displays=("${(@P)display_name}")
  local -i index
  for (( index = 1; index <= ${#values}; index++ )); do
    print -rn -- candidate$'\0'"$values[index]"$'\0'"$displays[index]"$'\0'
    (( ++candidate_count ))
  done
  return 0
}

mn() {
  print -u2 -- 'generated completion invoked a shell function instead of command mn.'
  return 99
}

print -rn -- mn-zsh-registration$'\0'1$'\0'
words=("$@")
CURRENT=$current
_mn
print -rn -- end$'\0'"$candidate_count"$'\0'
exit 0
