
# CounterpartyDto


## Properties

Name | Type
------------ | -------------
`id` | string
`code` | string
`name` | string
`unsettledAmount` | number

## Example

```typescript
import type { CounterpartyDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "code": null,
  "name": null,
  "unsettledAmount": null,
} satisfies CounterpartyDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CounterpartyDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


